using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>
/// 门户的已授权客户端：列出生效中的同意行，撤销用户自己授予的部分。
/// 管理员预授权的普通范围只读；离线访问始终由用户单独确认，可单独撤销。
/// </summary>
public sealed class AccountAuthorizationService(
    IdpDbContext db,
    ConsentService consents,
    TokenRevocationStore revocations,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<AccountAuthorizationSummary>> ListAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var rows = await (
                from consent in db.OidcConsents.AsNoTracking()
                join client in db.OidcClients.AsNoTracking() on consent.ClientId equals client.Id
                where consent.UserId == userId && consent.RevokedAt == null && client.Enabled
                select new
                {
                    consent.ScopeName,
                    consent.Source,
                    consent.GrantedAt,
                    consent.ResourceId,
                    RowClientId = client.Id,
                    ClientKey = client.ClientId,
                    client.DisplayName,
                    client.ConsentMode,
                })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return [];
        }

        var names = rows.Select(x => x.ScopeName).Distinct(StringComparer.Ordinal).ToList();
        var scopeNames = await db.OidcScopes
            .AsNoTracking()
            .Where(x => names.Contains(x.Name))
            .ToDictionaryAsync(x => x.Name, x => x.DisplayName, StringComparer.Ordinal, cancellationToken);

        var resourceIds = rows
            .Where(x => x.ResourceId is not null)
            .Select(x => x.ResourceId!.Value)
            .Distinct()
            .ToList();
        var resources = await db.OidcResources
            .AsNoTracking()
            .Where(x => resourceIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Identifier, x.DisplayName })
            .ToDictionaryAsync(x => x.Id, x => x, cancellationToken);

        return rows
            .GroupBy(x => new { x.RowClientId, x.DisplayName, x.ConsentMode, x.ResourceId })
            .Select(group =>
            {
                string? resourceIdentifier = null;
                string? resourceDisplayName = null;

                if (group.Key.ResourceId is { } resourceId
                    && resources.TryGetValue(resourceId, out var found))
                {
                    resourceIdentifier = found.Identifier;
                    resourceDisplayName = found.DisplayName;
                }

                return new AccountAuthorizationSummary(
                    group.Key.RowClientId,
                    group.First().ClientKey,
                    group.Key.DisplayName,
                    group.Key.ResourceId,
                    resourceIdentifier,
                    resourceDisplayName,
                    group.Key.ConsentMode == OidcConsentModes.Preauthorized,
                    group.Max(x => x.GrantedAt),
                    group
                        .OrderBy(x => x.ScopeName == CardoScopes.OfflineAccess)
                        .ThenBy(x => x.ScopeName, StringComparer.Ordinal)
                        .Select(x => new AccountAuthorizedScope(
                            x.ScopeName,
                            scopeNames.TryGetValue(x.ScopeName, out var displayName) ? displayName : x.ScopeName,
                            x.Source,
                            x.GrantedAt))
                        .ToList());
            })
            .OrderByDescending(x => x.GrantedAt)
            .ToList();
    }

    public async Task RevokeAsync(
        User user,
        Guid clientId,
        string? ip,
        CancellationToken cancellationToken)
    {
        var client = await db.OidcClients
                         .AsNoTracking()
                         .FirstOrDefaultAsync(x => x.Id == clientId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("客户端");

        var rows = await db.OidcConsents
            .Where(x => x.UserId == user.Id
                        && x.ClientId == clientId
                        && x.RevokedAt == null
                        && x.Source == OidcConsentSources.User)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            throw BusinessErrorException.Conflict("nothing_to_revoke", "没有可撤销的授权。");
        }

        var now = clock.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        foreach (var row in rows)
        {
            row.RevokedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await revocations.RevokeByUserClientAsync(
            user.Id,
            client.ClientId,
            cancellationToken,
            (NpgsqlTransaction)transaction.GetDbTransaction());

        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "account.authorization.revoked",
            user.Id,
            user.UserName,
            "client",
            client.ClientId,
            null,
            ip,
            cancellationToken);
    }

    public async Task RevokeOfflineAccessAsync(
        User user,
        Guid clientId,
        string? resourceIdentifier,
        string? ip,
        CancellationToken cancellationToken)
    {
        var client = await db.OidcClients
                         .AsNoTracking()
                         .FirstOrDefaultAsync(x => x.Id == clientId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("客户端");

        await consents.RevokeOfflineAccessAsync(
            user.Id,
            client.Id,
            client.ClientId,
            resourceIdentifier,
            cancellationToken);

        await audit.WriteAsync(
            "account.authorization.offline_revoked",
            user.Id,
            user.UserName,
            "client",
            client.ClientId,
            System.Text.Json.JsonSerializer.Serialize(new
            {
                resource = string.IsNullOrWhiteSpace(resourceIdentifier) ? null : resourceIdentifier,
            }),
            ip,
            cancellationToken);
    }
}
