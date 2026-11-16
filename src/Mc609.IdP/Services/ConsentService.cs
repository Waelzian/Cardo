using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Stores;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Services;

/// <summary>用户同意记录。offline_access 单独记录，即使客户端是管理员预授权。</summary>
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

    /// <summary>
    /// 只写入缺失的同意行；已有有效同意不重复写。
    /// <paramref name="source"/> 区分用户同意与预授权；offline_access 永远记为用户同意。
    /// </summary>
    public async Task GrantAsync(
        Guid userId,
        Guid clientId,
        IReadOnlyCollection<string> scopeNames,
        string source,
        CancellationToken cancellationToken)
    {
        if (scopeNames.Count == 0)
        {
            return;
        }

        var existing = await GetGrantedScopesAsync(userId, clientId, cancellationToken);
        var missing = scopeNames
            .Where(name => !existing.Contains(name))
            .Distinct(StringComparer.Ordinal)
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
            db.OidcConsents.Add(new OidcConsent
            {
                Id = Guid.CreateVersion7(),
                UserId = userId,
                ClientId = clientId,
                ResourceId = resourceIds.TryGetValue(scopeName, out var resourceId) ? resourceId : null,
                ScopeName = scopeName,
                Source = scopeName == Mc609Scopes.OfflineAccess
                    ? OidcConsentSources.User
                    : source,
                GrantedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>用户拒绝离线访问：撤销同意行，并撤销该客户端下的 refresh token。</summary>
    public async Task RevokeOfflineAccessAsync(
        Guid userId,
        Guid clientId,
        string externalClientId,
        CancellationToken cancellationToken)
    {
        var rows = await db.OidcConsents
            .Where(x => x.UserId == userId
                        && x.ClientId == clientId
                        && x.ScopeName == Mc609Scopes.OfflineAccess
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

        await revocations.RevokeRefreshByUserClientAsync(userId, externalClientId, cancellationToken);
    }
}
