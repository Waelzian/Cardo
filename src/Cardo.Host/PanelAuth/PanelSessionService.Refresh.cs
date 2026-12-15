using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.Host.PanelAuth;

public sealed partial class PanelSessionService
{
    private async Task<PanelSession?> RefreshAsync(
        PanelSession session,
        CancellationToken cancellationToken)
    {
        await using var lease = await refreshGate.AcquireAsync(session.Sid, cancellationToken);

        // 等待期间可能已被同一进程的其他请求刷新，先重读最新会话。
        var latest = await store.FindActiveAsync(session.Sid, cancellationToken);
        if (latest is null)
        {
            return null;
        }

        if (latest.AccessTokenExpiresAt > clock.UtcNow.Add(RefreshAhead))
        {
            return latest;
        }

        session = latest;
        var refreshToken = protector.Unprotect(session.RefreshTokenProtected);
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            await store.RevokeAsync(session.Sid, clock.UtcNow, cancellationToken);
            return null;
        }

        PanelTokenSet tokens;

        try
        {
            tokens = await oidc.RefreshAsync(refreshToken, cancellationToken);
        }
        catch (BusinessErrorException ex) when (ex.Code == "idp_unavailable")
        {
            // IdP 暂时不可用：保留 Cookie 与本地会话，返回 503，待恢复后可继续。
            throw;
        }
        catch (BusinessErrorException ex) when (ex.Code == "idp_token_rejected")
        {
            // 并发刷新时另一实例可能已经轮换成功，先重读本地会话再判断。
            var current = await store.FindActiveAsync(session.Sid, cancellationToken);
            if (current is null)
            {
                return null;
            }

            if (!IsSameTokens(session, current))
            {
                return current;
            }

            // 给跨实例提交留出极短窗口后再次确认，仍是同一旧 token 才撤销会话。
            await Task.Delay(TimeSpan.FromMilliseconds(150), cancellationToken);
            current = await store.FindActiveAsync(session.Sid, cancellationToken);
            if (current is null)
            {
                return null;
            }

            if (!IsSameTokens(session, current))
            {
                return current;
            }

            await store.RevokeAsync(session.Sid, clock.UtcNow, cancellationToken);
            return null;
        }

        var now = clock.UtcNow;
        var refreshTokenValue = string.IsNullOrWhiteSpace(tokens.RefreshToken)
            ? refreshToken
            : tokens.RefreshToken;

        var updated = await store.UpdateTokensAsync(
            session.Sid,
            protector.Protect(tokens.AccessToken),
            protector.Protect(refreshTokenValue),
            session.IdTokenProtected,
            tokens.Scope,
            now.AddSeconds(Math.Max(30, tokens.ExpiresIn)),
            session.RefreshTokenExpiresAt,
            session.ElevatedAt,
            session.Amr,
            now,
            session.RefreshTokenProtected,
            cancellationToken);

        if (!updated)
        {
            // 条件更新失败说明会话已被撤销或被其他请求更新，直接以最新状态为准。
            return await store.FindActiveAsync(session.Sid, cancellationToken);
        }

        return await store.FindActiveAsync(session.Sid, cancellationToken);
    }

    private bool IsSameTokens(PanelSession original, PanelSession current)
    {
        var originalAccess = protector.Unprotect(original.AccessTokenProtected);
        var currentAccess = protector.Unprotect(current.AccessTokenProtected);
        var originalRefresh = protector.Unprotect(original.RefreshTokenProtected);
        var currentRefresh = protector.Unprotect(current.RefreshTokenProtected);

        return string.Equals(originalAccess, currentAccess, StringComparison.Ordinal)
               && string.Equals(originalRefresh, currentRefresh, StringComparison.Ordinal);
    }

    private Task<PanelIntrospection> IntrospectAsync(string accessToken, CancellationToken cancellationToken)
        => oidc.IntrospectAsync(accessToken, cancellationToken);
}
