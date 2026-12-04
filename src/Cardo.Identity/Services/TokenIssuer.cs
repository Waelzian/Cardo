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
public sealed class TokenIssuer(
    IdpDbContext db,
    AccessTokenStore accessTokens,
    RefreshTokenStore refreshTokens,
    SessionStore sessions,
    SigningKeyService signingKeys,
    OidcIssuerAccessor issuerAccessor,
    IdpSettingsStore settingsStore,
    IClock clock)
{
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

    public async Task<IssuedToken> IssueForRefreshAsync(
        RefreshTokenRecord record,
        OidcClient client,
        IReadOnlyList<string> scopes,
        string refreshTokenPlaintext,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var user = await db.Users
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == record.UserId, cancellationToken)
                   ?? throw new OidcTokenException("invalid_grant", "用户不存在。");

        if (user.Status != UserStatuses.Active)
        {
            throw new OidcTokenException("invalid_grant", "用户当前不可用。");
        }

        if (await sessions.FindNotRevokedAsync(record.Sid, transaction, cancellationToken) is null)
        {
            throw new OidcTokenException("invalid_grant", "关联会话已失效。");
        }

        var settings = (await settingsStore.GetAsync(cancellationToken)).Oidc;
        var now = clock.UtcNow;
        var lifetime = await ResolveAccessLifetimeAsync(
            client,
            record.ResourceIdentifier,
            settings,
            cancellationToken);

        var accessToken = OidcTokenGenerator.NewAccessToken();
        var accessRecord = new AccessTokenRecord(
            Guid.CreateVersion7(),
            SecureTokens.Hash(accessToken),
            client.ClientId,
            record.UserId,
            record.Sid,
            record.ResourceIdentifier,
            JoinScopes(scopes),
            AccessTokenSources.RefreshToken,
            record.FamilyId,
            AuthorizationCodeId: null,
            ParentTokenId: record.Id,
            record.AuthTime,
            now,
            now.AddSeconds(lifetime),
            RevokedAt: null);

        await accessTokens.CreateAsync(accessRecord, transaction, cancellationToken);

        var idToken = scopes.Contains(CardoScopes.OpenId, StringComparer.Ordinal)
            ? await BuildIdTokenAsync(
                user,
                client,
                scopes,
                accessToken,
                record.Nonce,
                record.AuthTime,
                record.Amr,
                record.Sid,
                settings,
                cancellationToken)
            : null;

        return new IssuedToken(
            new TokenResponse(
                accessToken,
                "Bearer",
                lifetime,
                JoinScopes(scopes),
                refreshTokenPlaintext,
                idToken),
            accessRecord);
    }

    public async Task<IssuedToken> IssueClientCredentialsAsync(
        OidcClient client,
        string resourceIdentifier,
        IReadOnlyList<string> scopes,
        CancellationToken cancellationToken)
    {
        var settings = (await settingsStore.GetAsync(cancellationToken)).Oidc;
        var now = clock.UtcNow;
        var lifetime = await ResolveAccessLifetimeAsync(
            client,
            resourceIdentifier,
            settings,
            cancellationToken);

        var accessToken = OidcTokenGenerator.NewAccessToken();
        var accessRecord = new AccessTokenRecord(
            Guid.CreateVersion7(),
            SecureTokens.Hash(accessToken),
            client.ClientId,
            UserId: null,
            Sid: null,
            resourceIdentifier,
            JoinScopes(scopes),
            AccessTokenSources.ClientCredentials,
            FamilyId: null,
            AuthorizationCodeId: null,
            ParentTokenId: null,
            AuthTime: null,
            now,
            now.AddSeconds(lifetime),
            RevokedAt: null);

        await accessTokens.CreateAsync(accessRecord, cancellationToken);

        return new IssuedToken(
            new TokenResponse(
                accessToken,
                "Bearer",
                lifetime,
                JoinScopes(scopes),
                RefreshToken: null,
                IdToken: null),
            accessRecord);
    }

    public async Task<IssuedToken> IssueForDeviceAsync(
        DeviceCodeRecord device,
        OidcClient client,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(device.ClientId, client.ClientId, StringComparison.Ordinal))
        {
            throw new OidcTokenException("invalid_grant", "设备码不属于该客户端。");
        }

        if (device.UserId is null || device.Sid is null || device.AuthTime is null)
        {
            throw new OidcTokenException("invalid_grant", "设备授权缺少用户信息。");
        }

        var user = await db.Users
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == device.UserId.Value, cancellationToken)
                   ?? throw new OidcTokenException("invalid_grant", "用户不存在。");

        if (user.Status != UserStatuses.Active)
        {
            throw new OidcTokenException("invalid_grant", "用户当前不可用。");
        }

        if (await sessions.FindNotRevokedAsync(device.Sid.Value, transaction, cancellationToken) is null)
        {
            throw new OidcTokenException("invalid_grant", "关联会话已失效。");
        }

        var settings = (await settingsStore.GetAsync(cancellationToken)).Oidc;
        var now = clock.UtcNow;
        var scopes = SplitScopes(device.GrantedScope ?? device.Scope)
            .Where(scope => scope != CardoScopes.OfflineAccess || device.OfflineAccessGranted)
            .ToList();

        var resourceIdentifier = device.ResourceIdentifier
                                 ?? await issuerAccessor.GetIssuerAsync(cancellationToken);
        var lifetime = await ResolveAccessLifetimeAsync(
            client,
            device.ResourceIdentifier,
            settings,
            cancellationToken);

        var familyId = Guid.CreateVersion7();
        var accessToken = OidcTokenGenerator.NewAccessToken();

        var accessRecord = new AccessTokenRecord(
            Guid.CreateVersion7(),
            SecureTokens.Hash(accessToken),
            client.ClientId,
            device.UserId,
            device.Sid,
            resourceIdentifier,
            JoinScopes(scopes),
            AccessTokenSources.DeviceCode,
            familyId,
            AuthorizationCodeId: null,
            ParentTokenId: null,
            device.AuthTime,
            now,
            now.AddSeconds(lifetime),
            RevokedAt: null);

        await accessTokens.CreateAsync(accessRecord, transaction, cancellationToken);

        var idToken = scopes.Contains(CardoScopes.OpenId, StringComparer.Ordinal)
            ? await BuildIdTokenAsync(
                user,
                client,
                scopes,
                accessToken,
                nonce: null,
                device.AuthTime.Value,
                device.Amr,
                device.Sid.Value,
                settings,
                cancellationToken)
            : null;

        string? refreshToken = null;
        if (device.OfflineAccessGranted)
        {
            var plaintext = OidcTokenGenerator.NewRefreshToken();
            var days = client.RefreshTokenLifetimeDays ?? settings.RefreshTokenLifetimeDays;
            days = Math.Clamp(days, 1, OidcSettings.MaxRefreshTokenLifetimeDays);

            await refreshTokens.CreateAsync(
                new RefreshTokenRecord(
                    Guid.CreateVersion7(),
                    SecureTokens.Hash(plaintext),
                    familyId,
                    client.ClientId,
                    device.UserId.Value,
                    device.Sid.Value,
                    resourceIdentifier,
                    JoinScopes(scopes.Where(x => x != CardoScopes.OfflineAccess)),
                    Nonce: null,
                    device.AuthTime.Value,
                    device.Amr,
                    now,
                    now.AddDays(days),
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
                lifetime,
                JoinScopes(scopes.Where(x => x != CardoScopes.OfflineAccess)),
                refreshToken,
                idToken),
            accessRecord);
    }

    public async Task<string> BuildIdTokenAsync(
        User user,
        OidcClient client,
        IReadOnlyList<string> scopes,
        string accessToken,
        string? nonce,
        DateTimeOffset authTime,
        IReadOnlyList<string> amr,
        Guid sid,
        OidcSettings settings,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var lifetime = client.IdTokenLifetimeSeconds ?? settings.IdTokenLifetimeSeconds;
        lifetime = Math.Clamp(lifetime, 60, OidcSettings.MaxIdTokenLifetimeSeconds);

        var claims = new Dictionary<string, object>
        {
            ["sub"] = user.Id.ToString(),
            ["auth_time"] = authTime.ToUnixTimeSeconds(),
            ["azp"] = client.ClientId,
            ["amr"] = amr.ToArray(),
            ["sid"] = sid.ToString(),
            ["at_hash"] = ComputeAtHash(accessToken),
        };

        if (!string.IsNullOrEmpty(nonce))
        {
            claims["nonce"] = nonce;
        }

        if (scopes.Contains(CardoScopes.Profile, StringComparer.Ordinal))
        {
            claims["name"] = user.DisplayName;
            claims["preferred_username"] = user.UserName;
            claims["updated_at"] = user.UpdatedAt.ToUnixTimeSeconds();
        }

        if (scopes.Contains(CardoScopes.Email, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(user.Email))
        {
            claims["email"] = user.Email;
            claims["email_verified"] = user.EmailVerifiedAt is not null;
        }

        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
        var key = await signingKeys.GetActiveAsync(cancellationToken);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = client.ClientId,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = now.AddSeconds(lifetime).UtcDateTime,
            SigningCredentials = key.Credentials,
            Claims = claims,
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static IReadOnlyList<string> SplitScopes(string scope)
        => scope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static string JoinScopes(IEnumerable<string> scopes)
        => string.Join(' ', scopes);

    private async Task<int> ResolveAccessLifetimeAsync(
        OidcClient client,
        string? resourceIdentifier,
        OidcSettings settings,
        CancellationToken cancellationToken)
    {
        int? resourceLifetime = null;

        if (!string.IsNullOrWhiteSpace(resourceIdentifier)
            && resourceIdentifier.StartsWith(CardoResourceIdentifiers.Prefix, StringComparison.Ordinal))
        {
            resourceLifetime = await db.OidcResources
                .AsNoTracking()
                .Where(x => x.Identifier == resourceIdentifier)
                .Select(x => x.AccessTokenLifetimeSeconds)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var seconds = client.AccessTokenLifetimeSeconds
                      ?? resourceLifetime
                      ?? settings.AccessTokenLifetimeSeconds;

        return Math.Clamp(seconds, 60, OidcSettings.MaxAccessTokenLifetimeSeconds);
    }

    private static string ComputeAtHash(string accessToken)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(accessToken));
        return WebEncoders.Base64UrlEncode(hash[..16]);
    }
}
