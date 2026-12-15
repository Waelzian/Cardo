using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Security;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

public sealed record PanelSessionContext(
    string Sid,
    Guid UserId,
    string UserName,
    string DisplayName,
    string? Email,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Roles,
    DateTimeOffset AuthTime,
    DateTimeOffset? ElevatedAt,
    string? ElevatedMethod,
    int StepUpWindowSeconds,
    bool MfaAvailable,
    IReadOnlyList<string> MfaStrengthMethods,
    IReadOnlyList<string> Amr,
    bool BreakGlass,
    DateTimeOffset AccessTokenExpiresAt);

/// <summary>
/// 面板会话编排：OIDC 换码后落库、请求前刷新与 introspection、本地 break-glass。
/// </summary>
public sealed partial class PanelSessionService(
    PanelSessionStore store,
    PanelOidcClient oidc,
    PanelTokenProtector protector,
    PanelRefreshGate refreshGate,
    IOptions<PanelOptions> options,
    IClock clock)
{
    private static readonly TimeSpan RefreshAhead = TimeSpan.FromSeconds(60);

    public async Task<PanelSessionContext> CreateFromLoginAsync(
        PanelTokenSet tokens,
        PanelIdTokenClaims idClaims,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(idClaims.Subject, out var userId))
        {
            throw new BusinessErrorException(
                502,
                "idp_subject_invalid",
                "身份服务返回的用户标识无效。");
        }

        var now = clock.UtcNow;
        var pane = options.Value;
        var session = new PanelSession
        {
            Sid = NewSid(),
            UserId = userId,
            UserName = idClaims.UserName ?? idClaims.Subject,
            DisplayName = string.IsNullOrWhiteSpace(idClaims.Name) ? idClaims.UserName ?? idClaims.Subject : idClaims.Name,
            Email = idClaims.Email,
            AccessTokenProtected = protector.Protect(tokens.AccessToken),
            RefreshTokenProtected = string.IsNullOrWhiteSpace(tokens.RefreshToken)
                ? null
                : protector.Protect(tokens.RefreshToken),
            IdTokenProtected = string.IsNullOrWhiteSpace(tokens.IdToken)
                ? null
                : protector.Protect(tokens.IdToken),
            Scope = tokens.Scope,
            AccessTokenExpiresAt = now.AddSeconds(Math.Max(30, tokens.ExpiresIn)),
            RefreshTokenExpiresAt = now.AddDays(30),
            AuthTime = idClaims.AuthTime,
            Amr = JsonSerializer.Serialize(idClaims.Amr),
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.AddHours(Math.Max(1, pane.SessionIdleHours)),
            AbsoluteExpiresAt = now.AddHours(Math.Max(1, pane.SessionAbsoluteHours)),
        };

        await store.CreateAsync(session, cancellationToken);
        return await BuildContextAsync(session, cancellationToken);
    }

    public async Task<PanelSessionContext?> ValidateAsync(string sid, CancellationToken cancellationToken)
    {
        var session = await store.FindActiveAsync(sid, cancellationToken);
        if (session is null)
        {
            return null;
        }

        if (session.BreakGlass)
        {
            return BuildBreakGlassContext(session);
        }

        if (session.AccessTokenExpiresAt <= clock.UtcNow.Add(RefreshAhead))
        {
            session = await RefreshAsync(session, cancellationToken);
            if (session is null)
            {
                return null;
            }
        }

        var accessToken = protector.Unprotect(session.AccessTokenProtected);
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            await store.RevokeAsync(session.Sid, clock.UtcNow, cancellationToken);
            return null;
        }

        var introspection = await IntrospectAsync(accessToken, cancellationToken);
        if (!introspection.Active)
        {
            await store.RevokeAsync(session.Sid, clock.UtcNow, cancellationToken);
            return null;
        }

        var now = clock.UtcNow;
        if (now - session.LastSeenAt > TimeSpan.FromSeconds(60))
        {
            var expiresAt = now.AddHours(Math.Max(1, options.Value.SessionIdleHours));
            if (expiresAt > session.AbsoluteExpiresAt)
            {
                expiresAt = session.AbsoluteExpiresAt;
            }

            await store.TouchAsync(session.Sid, now, expiresAt, cancellationToken);
        }

        return new PanelSessionContext(
            session.Sid,
            session.UserId,
            session.UserName,
            session.DisplayName,
            session.Email,
            introspection.Permissions,
            introspection.Roles,
            introspection.AuthTime ?? session.AuthTime,
            introspection.ElevatedAt ?? session.ElevatedAt,
            introspection.ElevatedMethod,
            introspection.StepUpWindowSeconds,
            introspection.MfaAvailable,
            introspection.MfaStrengthMethods,
            introspection.Amr.Count > 0 ? introspection.Amr : ParseAmr(session.Amr),
            false,
            session.AccessTokenExpiresAt);
    }

    public async Task<string> GetAccessTokenAsync(string sid, CancellationToken cancellationToken)
    {
        var session = await store.FindActiveAsync(sid, cancellationToken)
                      ?? throw new BusinessErrorException(
                          401,
                          "session_invalid",
                          "会话已失效，请重新登录。");

        if (session.BreakGlass)
        {
            throw new BusinessErrorException(
                403,
                "break_glass_no_token",
                "break-glass 会话不能调用身份服务，请使用正常登录。");
        }

        if (session.AccessTokenExpiresAt <= clock.UtcNow.Add(RefreshAhead))
        {
            session = await RefreshAsync(session, cancellationToken)
                      ?? throw new BusinessErrorException(
                          401,
                          "session_invalid",
                          "会话已失效，请重新登录。");
        }

        var accessToken = protector.Unprotect(session.AccessTokenProtected);
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            await store.RevokeAsync(session.Sid, clock.UtcNow, cancellationToken);
            throw new BusinessErrorException(401, "session_invalid", "会话已失效，请重新登录。");
        }

        return accessToken;
    }

    public async Task<PanelSessionContext> CreateBreakGlassAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var minutes = Math.Clamp(options.Value.BreakGlassMinutes, 5, 240);
        var session = new PanelSession
        {
            Sid = NewSid(),
            UserId = Guid.Empty,
            UserName = "break-glass",
            DisplayName = "Break-glass 管理员",
            AccessTokenProtected = string.Empty,
            AccessTokenExpiresAt = now.AddMinutes(minutes),
            Scope = string.Empty,
            AuthTime = now,
            BreakGlass = true,
            CreatedAt = now,
            LastSeenAt = now,
            ExpiresAt = now.AddMinutes(minutes),
            AbsoluteExpiresAt = now.AddMinutes(minutes),
        };

        await store.CreateAsync(session, cancellationToken);
        return BuildBreakGlassContext(session);
    }

    public async Task<bool> RefreshObservationAsync(string sid, CancellationToken cancellationToken)
    {
        var session = await store.FindActiveAsync(sid, cancellationToken);
        if (session is null || session.BreakGlass)
        {
            return false;
        }

        var accessToken = protector.Unprotect(session.AccessTokenProtected);
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return false;
        }

        var introspection = await IntrospectAsync(accessToken, cancellationToken);
        if (!introspection.Active)
        {
            return false;
        }

        await store.UpdateObservationAsync(
            session.Sid,
            introspection.ElevatedAt,
            introspection.Amr.Count > 0 ? JsonSerializer.Serialize(introspection.Amr) : null,
            clock.UtcNow,
            cancellationToken);

        return true;
    }

    public Task RevokeAsync(string sid, CancellationToken cancellationToken)
        => store.RevokeAsync(sid, clock.UtcNow, cancellationToken);

    public async Task<string?> GetIdTokenHintAsync(string sid, CancellationToken cancellationToken)
    {
        var session = await store.FindActiveAsync(sid, cancellationToken);
        return session is null ? null : protector.Unprotect(session.IdTokenProtected);
    }

    /// <summary>退出审计用：不依赖 IdP，直接读本地面板会话的账号名。</summary>
    public async Task<string?> GetUserNameAsync(string sid, CancellationToken cancellationToken)
        => (await store.FindActiveAsync(sid, cancellationToken))?.UserName;
}
