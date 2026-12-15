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

public sealed partial class TokenIssuer
{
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
}
