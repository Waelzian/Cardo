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
}
