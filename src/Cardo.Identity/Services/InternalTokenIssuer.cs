using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Cardo.Identity.Services;

/// <summary>
/// 把 opaque 访问令牌转换成网关转发给业务资源的内部 JWT。
/// 签名复用平台签名密钥与 JWKS；身份声明按资源白名单 + 用户同意双门烘焙。
/// </summary>
public sealed class InternalTokenIssuer(
    IdpDbContext db,
    ConsentService consents,
    SigningKeyService signingKeys,
    OidcIssuerAccessor issuerAccessor,
    IdpSettingsStore settingsStore,
    IClock clock)
{
    public async Task<CachedInternalToken> IssueAsync(
        AccessTokenRecord accessToken,
        CancellationToken cancellationToken)
    {
        if (!accessToken.ResourceIdentifier.StartsWith(CardoResourceIdentifiers.Prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("该访问令牌不面向业务资源，不能签发内部 JWT。");
        }

        var settings = (await settingsStore.GetAsync(cancellationToken)).Oidc;
        var now = clock.UtcNow;
        var lifetime = Math.Clamp(settings.InternalTokenLifetimeSeconds, 15, 300);

        var resource = await db.OidcResources
                           .AsNoTracking()
                           .FirstOrDefaultAsync(
                               x => x.Identifier == accessToken.ResourceIdentifier,
                               cancellationToken)
                       ?? throw new InvalidOperationException("目标资源不存在。");

        if (!resource.Enabled)
        {
            throw new InvalidOperationException("目标资源已停用。");
        }

        var client = await db.OidcClients
                         .AsNoTracking()
                         .FirstOrDefaultAsync(x => x.ClientId == accessToken.ClientId, cancellationToken)
                     ?? throw new InvalidOperationException("客户端不存在。");

        if (!client.Enabled)
        {
            throw new InvalidOperationException("客户端已停用。");
        }

        User? user = null;
        if (accessToken.UserId is { } userId)
        {
            user = await db.Users
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == userId, cancellationToken)
                   ?? throw new InvalidOperationException("用户不存在。");

            if (user.Status != UserStatuses.Active)
            {
                throw new InvalidOperationException("用户已停用。");
            }
        }

        var jti = Guid.NewGuid().ToString("N");

        // scope 只携带业务 Scope；openid/profile 等平台 Scope 属于 IdP 契约面，
        // 业务服务不应看到（规格 2.4）。
        var businessScopes = accessToken.Scope
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(scope => !CardoScopes.IsPlatformScope(scope))
            .ToList();

        var claims = new Dictionary<string, object>
        {
            ["sub"] = user?.Id.ToString() ?? accessToken.ClientId,
            ["aud"] = accessToken.ResourceIdentifier,
            ["azp"] = accessToken.ClientId,
            ["scope"] = string.Join(' ', businessScopes),
            ["jti"] = jti,
        };

        if (accessToken.Sid is { } sid)
        {
            claims["sid"] = sid.ToString();
        }

        if (user is not null)
        {
            await AddIdentityClaimsAsync(
                claims,
                user,
                client.Id,
                resource,
                settings.InternalTokenGroupsLimit,
                cancellationToken);
        }

        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
        var key = await signingKeys.GetActiveAsync(cancellationToken);
        var expiresAt = now.AddSeconds(lifetime);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = key.Credentials,
            Claims = claims,
        };

        var jwt = new JsonWebTokenHandler().CreateToken(descriptor);

        return new CachedInternalToken(
            jwt,
            expiresAt,
            accessToken.UserId,
            accessToken.Sid,
            accessToken.ClientId,
            accessToken.ResourceIdentifier);
    }

    /// <summary>
    /// 双门规则：资源白名单开启且该客户端对该用户存在对应平台 Scope 的有效同意/预授权。
    /// groups 超过上限时整项省略并写 groups_truncated。
    /// </summary>
    private async Task AddIdentityClaimsAsync(
        Dictionary<string, object> claims,
        User user,
        Guid clientId,
        OidcResource resource,
        int groupsLimit,
        CancellationToken cancellationToken)
    {
        if (!resource.IncludeEmailClaim && !resource.IncludeGroupsClaim)
        {
            return;
        }

        var consented = await consents.GetGrantedScopesAsync(user.Id, clientId, cancellationToken);

        if (resource.IncludeEmailClaim
            && consented.Contains(CardoScopes.Email, StringComparer.Ordinal)
            && !string.IsNullOrWhiteSpace(user.Email))
        {
            claims["email"] = user.Email;
            claims["email_verified"] = user.EmailVerifiedAt is not null;
        }

        if (!resource.IncludeGroupsClaim || !consented.Contains(CardoScopes.Groups, StringComparer.Ordinal))
        {
            return;
        }

        var groups = await (
                from membership in db.GroupMembers.AsNoTracking()
                join groupRow in db.UserGroups.AsNoTracking() on membership.GroupId equals groupRow.Id
                where membership.UserId == user.Id
                select groupRow.Name)
            .OrderBy(x => x)
            .ToListAsync(cancellationToken);

        if (groups.Count <= groupsLimit)
        {
            claims["groups"] = groups.ToArray();
        }
        else
        {
            claims["groups_truncated"] = true;
        }
    }
}
