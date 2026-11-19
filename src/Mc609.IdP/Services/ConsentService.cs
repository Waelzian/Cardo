using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Stores;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Services;

/// <summary>
/// 用户同意记录。offline_access 单独记录，即使客户端是管理员预授权；
/// 授权请求携带资源时，offline_access 行写入该资源，撤销只影响该资源。
/// </summary>
public sealed class ConsentService(
    Mc609DbContext db,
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

    /// <summary>离线访问按「客户端 + 资源」判定；resourceIdentifier 为空表示平台级离线同意。</summary>
    public async Task<bool> HasOfflineAccessAsync(
        Guid userId,
        Guid clientId,
        string? resourceIdentifier,
        CancellationToken cancellationToken)
    {
        var resourceId = await ResolveResourceIdAsync(resourceIdentifier, cancellationToken);
        return await db.OidcConsents
            .AsNoTracking()
            .AnyAsync(
                x => x.UserId == userId
                     && x.ClientId == clientId
                     && x.ScopeName == Mc609Scopes.OfflineAccess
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

        var offlineResourceId = await ResolveResourceIdAsync(resourceIdentifier, cancellationToken);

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
            .Where(name => name == Mc609Scopes.OfflineAccess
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
            var isOffline = scopeName == Mc609Scopes.OfflineAccess;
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
    /// 用户拒绝离线访问：撤销该资源的 offline_access 同意行，并只撤销该资源的刷新令牌。
    /// </summary>
    public async Task RevokeOfflineAccessAsync(
        Guid userId,
        Guid clientId,
        string externalClientId,
        string? resourceIdentifier,
        CancellationToken cancellationToken)
    {
        var resourceId = await ResolveResourceIdAsync(resourceIdentifier, cancellationToken);

        var rows = await db.OidcConsents
            .Where(x => x.UserId == userId
                        && x.ClientId == clientId
                        && x.ScopeName == Mc609Scopes.OfflineAccess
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
            string.IsNullOrWhiteSpace(resourceIdentifier) ? null : resourceIdentifier.Trim(),
            cancellationToken);
    }

    private async Task<Guid?> ResolveResourceIdAsync(
        string? resourceIdentifier,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(resourceIdentifier))
        {
            return null;
        }

        var identifier = resourceIdentifier.Trim();
        return await db.OidcResources
            .AsNoTracking()
            .Where(x => x.Identifier == identifier)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
