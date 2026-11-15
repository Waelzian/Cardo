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

    /// <summary>只写入缺失的同意行；已有有效同意不重复写。</summary>
    public async Task GrantAsync(
        Guid userId,
        Guid clientId,
        IReadOnlyDictionary<string, Guid?> scopes,
        CancellationToken cancellationToken)
    {
        if (scopes.Count == 0)
        {
            return;
        }

        var existing = await GetGrantedScopesAsync(userId, clientId, cancellationToken);
        var now = clock.UtcNow;

        foreach (var (scopeName, resourceId) in scopes)
        {
            if (existing.Contains(scopeName))
            {
                continue;
            }

            db.OidcConsents.Add(new OidcConsent
            {
                Id = Guid.CreateVersion7(),
                UserId = userId,
                ClientId = clientId,
                ResourceId = resourceId,
                ScopeName = scopeName,
                Source = "user",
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
