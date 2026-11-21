using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Stores;
using Cardo.Shared;

namespace Cardo.Identity.Services;

/// <summary>
/// 令牌签发前的实时授权校验。管理端缩权、资源停用或同意撤销后，
/// 即使旧 refresh/code/device 仍存在，也不能再据此签发新令牌。
/// </summary>
public sealed class OidcGrantPolicy(
    ClientStore clients,
    ConsentService consents,
    OidcIssuerAccessor issuerAccessor)
{
    /// <summary>
    /// 重新加载客户端并校验用户、资源、scope 与同意记录。调用方必须已在签发事务中，
    /// 这样本次校验和随后的令牌插入看到的是同一个数据库快照。
    /// </summary>
    public async Task<OidcClient> RequireCurrentAuthorizationAsync(
        string clientId,
        Guid userId,
        string? resourceIdentifier,
        IReadOnlyCollection<string> scopes,
        bool requireOfflineAccess,
        CancellationToken cancellationToken)
    {
        var client = await clients.FindByClientIdAsync(clientId, cancellationToken)
                     ?? throw new OidcTokenException("invalid_grant", "客户端不存在。");

        if (!client.Enabled)
        {
            throw new OidcTokenException("invalid_grant", "客户端已停用。");
        }

        var tokenScopes = scopes
            .Where(scope => scope != CardoScopes.OfflineAccess)
            .ToHashSet(StringComparer.Ordinal);

        var allowedScopes = client.AllowedScopes
            .Where(x => x.Scope is not null)
            .Select(x => x.Scope!.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (tokenScopes.Any(scope => !allowedScopes.Contains(scope)))
        {
            throw new OidcTokenException("invalid_grant", "客户端允许的 scope 已变更，请重新授权。");
        }

        if (IsBusinessResource(resourceIdentifier))
        {
            var allowedResource = client.AllowedResources
                .FirstOrDefault(x => x.Resource is not null
                                     && string.Equals(
                                         x.Resource.Identifier,
                                         resourceIdentifier,
                                         StringComparison.Ordinal));

            if (allowedResource?.Resource is null || !allowedResource.Resource.Enabled)
            {
                throw new OidcTokenException("invalid_grant", "资源已停用或不再授权给该客户端。");
            }

            foreach (var scope in tokenScopes.Where(scope => !CardoScopes.IsPlatformScope(scope)))
            {
                var allowedScope = client.AllowedScopes
                    .FirstOrDefault(x => x.Scope is not null
                                         && string.Equals(x.Scope.Name, scope, StringComparison.Ordinal));

                if (allowedScope?.Scope?.ResourceId != allowedResource.ResourceId)
                {
                    throw new OidcTokenException("invalid_grant", "scope 与资源不再匹配。");
                }
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(resourceIdentifier))
            {
                var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
                if (!string.Equals(resourceIdentifier, issuer, StringComparison.Ordinal))
                {
                    throw new OidcTokenException("invalid_grant", "资源标识与平台 issuer 不一致。");
                }
            }

            if (tokenScopes.Any(scope => !CardoScopes.IsPlatformScope(scope)))
            {
                throw new OidcTokenException("invalid_grant", "平台令牌不能包含业务 scope。");
            }
        }

        var granted = await consents.GetGrantedScopesAsync(userId, client.Id, cancellationToken);
        if (tokenScopes.Any(scope => scope != CardoScopes.OfflineAccess && !granted.Contains(scope)))
        {
            throw new OidcTokenException("invalid_grant", "用户同意已被撤销，请重新授权。");
        }

        // 离线同意按「客户端 + 资源」核对；平台级令牌对应 resource_identifier IS NULL。
        if ((tokenScopes.Contains(CardoScopes.OfflineAccess) || requireOfflineAccess)
            && !await consents.HasOfflineAccessAsync(
                userId,
                client.Id,
                resourceIdentifier,
                cancellationToken))
        {
            throw new OidcTokenException("invalid_grant", "离线访问授权已失效，请重新授权。");
        }

        if (requireOfflineAccess
            && (!client.AllowOfflineAccess
                || !allowedScopes.Contains(CardoScopes.OfflineAccess)))
        {
            throw new OidcTokenException("invalid_grant", "离线访问授权已失效，请重新授权。");
        }

        return client;
    }

    /// <summary>UserInfo 使用：客户端当前是否仍允许令牌携带的全部 scope。</summary>
    public static bool ClientAllowsScopes(OidcClient client, IEnumerable<string> scopes)
    {
        var allowed = client.AllowedScopes
            .Where(x => x.Scope is not null)
            .Select(x => x.Scope!.Name)
            .ToHashSet(StringComparer.Ordinal);

        return scopes.All(scope => allowed.Contains(scope));
    }

    public static bool IsBusinessResource(string? resourceIdentifier)
        => !string.IsNullOrWhiteSpace(resourceIdentifier)
           && resourceIdentifier.StartsWith(CardoResourceIdentifiers.Prefix, StringComparison.Ordinal);
}