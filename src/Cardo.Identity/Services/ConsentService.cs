using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>
/// 用户同意记录。offline_access 单独记录，即使客户端是管理员预授权；
/// 授权请求携带资源时，offline_access 行写入该资源，撤销只影响该资源。
/// </summary>
public sealed class ConsentService(
    CardoDbContext db,
    TokenRevocationStore revocations,
    IClock clock)
{
    public async Task<HashSet<string>> GetGrantedScopesAsync(
        Guid userId,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var names = await db.OidcConsents
            .AsNoTracking()
            .Where(x => x.UserId == userId
                        && x.ClientId == clientId
                        && x.RevokedAt == null)
            .Select(x => x.ScopeName)
            .ToListAsync(cancellationToken);

        return names.ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>离线访问按「客户端 + 资源」判定；resourceIdentifier 为空表示平台级离线同意。
    /// 资源已不存在时视为无离线同意，不得匹配平台级行。</summary>
    public async Task<bool> HasOfflineAccessAsync(
        Guid userId,
        Guid clientId,
        string? resourceIdentifier,
        CancellationToken cancellationToken)
    {
        if (!TryGetResourceIdentifier(resourceIdentifier, out var identifier))
        {
            return false;
        }

        var resourceId = await ResolveResourceIdAsync(identifier, cancellationToken);
        if (resourceId is null)
        {
            return false;
        }

        return await db.OidcConsents
            .AsNoTracking()
            .AnyAsync(
                x => x.UserId == userId
                     && x.ClientId == clientId
                     && x.ScopeName == CardoScopes.OfflineAccess
                     && x.ResourceId == resourceId
                     && x.RevokedAt == null,
                cancellationToken);
    }

    /// <summary>
    /// 只写入缺失的同意行；已有有效同意不重复写。普通 Scope 按 Scope 归属资源记录，
    /// offline_access 使用本次授权请求的资源。
    /// </summary>
    public async Task GrantAsync(
        Guid userId,
        Guid clientId,
        IReadOnlyCollection<string> scopeNames,
        string source,
        string? resourceIdentifier,
        CancellationToken cancellationToken)
    {
        if (scopeNames.Count == 0)
        {
            return;
        }

        // 平台级授权没有资源标识；只有携带资源但资源已不存在时才拒绝，
        // 不能降级为平台级同意。
        var trimmedResource = resourceIdentifier?.Trim() ?? string.Empty;
        Guid? offlineResourceId = null;

        if (trimmedResource.Length > 0)
        {
            offlineResourceId = await ResolveResourceIdAsync(trimmedResource, cancellationToken);
            if (offlineResourceId is null)
            {
                throw BusinessErrorException.Invalid(
                    "invalid_resource",
                    "授权请求中的业务资源不存在，请重新发起授权。");
            }
        }

        var existing = await db.OidcConsents
            .AsNoTracking()
            .Where(x => x.UserId == userId
                        && x.ClientId == clientId
                        && x.RevokedAt == null)
            .Select(x => new { x.ScopeName, x.ResourceId })
            .ToListAsync(cancellationToken);

        var requested = scopeNames
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var missing = requested
            .Where(name => name == CardoScopes.OfflineAccess
                ? !existing.Any(row => row.ScopeName == name && row.ResourceId == offlineResourceId)
                : !existing.Any(row => row.ScopeName == name))
            .ToList();

        if (missing.Count == 0)
        {
            return;
        }

        var resourceIds = await db.OidcScopes
            .AsNoTracking()
            .Where(x => missing.Contains(x.Name))
            .ToDictionaryAsync(x => x.Name, x => x.ResourceId, StringComparer.Ordinal, cancellationToken);

        var now = clock.UtcNow;

        foreach (var scopeName in missing)
        {
            var isOffline = scopeName == CardoScopes.OfflineAccess;
            db.OidcConsents.Add(new OidcConsent
            {
                Id = Guid.CreateVersion7(),
                UserId = userId,
                ClientId = clientId,
                ResourceId = isOffline
                    ? offlineResourceId
                    : resourceIds.TryGetValue(scopeName, out var resourceId) ? resourceId : null,
                ScopeName = scopeName,
                Source = isOffline ? OidcConsentSources.User : source,
                GrantedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// 用户拒绝离线访问：撤销对应资源的 offline_access 同意行，并只撤销该资源的刷新令牌。
    /// 空资源标识表示平台级授权（resource_id IS NULL）；携带但资源不存在时不做任何处理，
    /// 避免误伤其他资源或平台级的同意行与刷新令牌。
    /// </summary>
    public async Task RevokeOfflineAccessAsync(
        Guid userId,
        Guid clientId,
        string externalClientId,
        string? resourceIdentifier,
        CancellationToken cancellationToken)
    {
        var trimmedResource = resourceIdentifier?.Trim() ?? string.Empty;
        Guid? resourceId = null;

        if (trimmedResource.Length > 0)
        {
            resourceId = await ResolveResourceIdAsync(trimmedResource, cancellationToken);
            if (resourceId is null)
            {
                return;
            }
        }

        var rows = await db.OidcConsents
            .Where(x => x.UserId == userId
                        && x.ClientId == clientId
                        && x.ScopeName == CardoScopes.OfflineAccess
                        && x.ResourceId == resourceId
                        && x.RevokedAt == null)
            .ToListAsync(cancellationToken);

        if (rows.Count > 0)
        {
            var now = clock.UtcNow;
            foreach (var row in rows)
            {
                row.RevokedAt = now;
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        await revocations.RevokeRefreshByUserClientResourceAsync(
            userId,
            externalClientId,
            trimmedResource.Length == 0 ? null : trimmedResource,
            cancellationToken);
    }

    /// <summary>区分「平台级（空）」与「携带资源标识」。携带时空白视为无效请求。</summary>
    private static bool TryGetResourceIdentifier(string? resourceIdentifier, out string identifier)
    {
        identifier = resourceIdentifier?.Trim() ?? string.Empty;
        return identifier.Length > 0;
    }

    private async Task<Guid?> ResolveResourceIdAsync(
        string resourceIdentifier,
        CancellationToken cancellationToken)
    {
        return await db.OidcResources
            .AsNoTracking()
            .Where(x => x.Identifier == resourceIdentifier)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
