using System.Security.Cryptography;
using Cardo.Identity.Settings;
using System.Text;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>签发结果：令牌响应与其访问令牌记录（供事务提交后预烘焙内部 JWT）。</summary>
public sealed record IssuedToken(TokenResponse Response, AccessTokenRecord AccessRecord);

/// <summary>
/// 令牌签发。access token 恒为 opaque；ID Token 用 RS256；
/// refresh token 只在 offline_access 获准时签发。
/// 内部 JWT 预烘焙由调用方在事务提交后执行，避免回滚后留下孤儿缓存。
/// </summary>
public sealed partial class TokenIssuer
{
    private readonly IdpDbContext db;
    private readonly AccessTokenStore accessTokens;
    private readonly RefreshTokenStore refreshTokens;
    private readonly SessionStore sessions;
    private readonly SigningKeyService signingKeys;
    private readonly OidcIssuerAccessor issuerAccessor;
    private readonly IdpSettingsStore settingsStore;
    private readonly IClock clock;

    public TokenIssuer(
        IdpDbContext db,
        AccessTokenStore accessTokens,
        RefreshTokenStore refreshTokens,
        SessionStore sessions,
        SigningKeyService signingKeys,
        OidcIssuerAccessor issuerAccessor,
        IdpSettingsStore settingsStore,
        IClock clock)
    {
        this.db = db;
        this.accessTokens = accessTokens;
        this.refreshTokens = refreshTokens;
        this.sessions = sessions;
        this.signingKeys = signingKeys;
        this.issuerAccessor = issuerAccessor;
        this.settingsStore = settingsStore;
        this.clock = clock;
    }

    public async Task<IssuedToken> IssueForAuthorizationCodeAsync(
        AuthorizationCodeRecord code,
        OidcClient client,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var user = await db.Users
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == code.UserId, cancellationToken)
                   ?? throw new OidcTokenException("invalid_grant", "用户不存在。");

        if (user.Status != UserStatuses.Active)
        {
            throw new OidcTokenException("invalid_grant", "用户当前不可用。");
        }

        if (await sessions.FindActiveAsync(code.Sid, transaction, cancellationToken) is null)
        {
            throw new OidcTokenException("invalid_grant", "关联会话已失效。");
        }

        var scopes = SplitScopes(code.Scope);
        var settings = (await settingsStore.GetAsync(cancellationToken)).Oidc;
        var now = clock.UtcNow;

        var offlineGranted = code.OfflineAccessGranted;

        var resourceIdentifier = code.ResourceIdentifier
                                 ?? await issuerAccessor.GetIssuerAsync(cancellationToken);

        var accessLifetime = await ResolveAccessLifetimeAsync(
            client,
            code.ResourceIdentifier,
            settings,
            cancellationToken);

        var accessToken = OidcTokenGenerator.NewAccessToken();
        var accessRecord = new AccessTokenRecord(
            Guid.CreateVersion7(),
            SecureTokens.Hash(accessToken),
            client.ClientId,
            code.UserId,
            code.Sid,
            resourceIdentifier,
            code.Scope,
            AccessTokenSources.AuthorizationCode,
            code.FamilyId,
            code.Id,
            ParentTokenId: null,
            code.AuthTime,
            now,
            now.AddSeconds(accessLifetime),
            RevokedAt: null);

        await accessTokens.CreateAsync(accessRecord, transaction, cancellationToken);

        var idToken = scopes.Contains(CardoScopes.OpenId, StringComparer.Ordinal)
            ? await BuildIdTokenAsync(
                user,
                client,
                scopes,
                accessToken,
                code.Nonce,
                code.AuthTime,
                code.Amr,
                code.Sid,
                settings,
                cancellationToken)
            : null;

        string? refreshToken = null;
        if (offlineGranted)
        {
            var plaintext = OidcTokenGenerator.NewRefreshToken();
            var refreshDays = client.RefreshTokenLifetimeDays ?? settings.RefreshTokenLifetimeDays;
            refreshDays = Math.Clamp(refreshDays, 1, OidcSettings.MaxRefreshTokenLifetimeDays);

            await refreshTokens.CreateAsync(
                new RefreshTokenRecord(
                    Guid.CreateVersion7(),
                    SecureTokens.Hash(plaintext),
                    code.FamilyId,
                    client.ClientId,
                    code.UserId,
                    code.Sid,
                    resourceIdentifier,
                    JoinScopes(scopes.Where(x => x != CardoScopes.OfflineAccess)),
                    code.Nonce,
                    code.AuthTime,
                    code.Amr,
                    now,
                    now.AddDays(refreshDays),
                    UsedAt: null,
                    RotatedTo: null,
                    RevokedAt: null,
                    ReuseDetectedAt: null),
                transaction,
                cancellationToken);

            refreshToken = plaintext;
        }

        return new IssuedToken(
            new TokenResponse(
                accessToken,
                "Bearer",
                accessLifetime,
                JoinScopes(scopes.Where(x => x != CardoScopes.OfflineAccess)),
                refreshToken,
                idToken),
            accessRecord);
    }

    public static IReadOnlyList<string> SplitScopes(string scope)
        => scope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static string JoinScopes(IEnumerable<string> scopes)
        => string.Join(' ', scopes);
}
