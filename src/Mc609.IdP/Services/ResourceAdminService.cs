using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Stores;
using Mc609.Platform;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Services;

/// <summary>业务资源管理。标识符创建后不可变；资源默认有效期不能超过平台上限。</summary>
public sealed class ResourceAdminService(
    Mc609DbContext db,
    ScopeAdminService scopes,
    TokenRevocationStore revocations,
    AuditLogWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<ResourceSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var resources = await db.OidcResources
            .AsNoTracking()
            .Include(x => x.Scopes)
            .OrderBy(x => x.Identifier)
            .ToListAsync(cancellationToken);

        var clientCounts = await GetClientCountsAsync(cancellationToken);
        return resources
            .Select(x => ToSummary(x, clientCounts.TryGetValue(x.Id, out var count) ? count : 0))
            .ToList();
    }

    public async Task<ResourceDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var resource = await db.OidcResources
                           .AsNoTracking()
                           .Include(x => x.Scopes)
                           .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                       ?? throw BusinessErrorException.NotFound("资源");

        var clientCounts = await GetClientCountsAsync(cancellationToken);
        var scopeInfos = await scopes.BuildInfosAsync(
            resource.Scopes.Select(x => x.Id).ToList(),
            cancellationToken);

        return new ResourceDetail(
            ToSummary(resource, clientCounts.TryGetValue(resource.Id, out var count) ? count : 0),
            resource.Description,
            resource.AccessTokenLifetimeSeconds,
            resource.IncludeEmailClaim,
            resource.IncludeGroupsClaim,
            scopeInfos);
    }

    public async Task<ResourceDetail> CreateAsync(
        CreateResourceInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var identifier = input.Identifier.Trim();
        OidcValidation.ValidateResourceIdentifier(identifier);
        OidcValidation.ValidateDisplayName(input.DisplayName, "资源名称");
        OidcValidation.ValidateDescription(input.Description);

        if (input.AccessTokenLifetimeSeconds is { } lifetime
            && (lifetime < 60 || lifetime > OidcSettings.MaxAccessTokenLifetimeSeconds))
        {
            throw BusinessErrorException.Invalid(
                "invalid_lifetime",
                $"access token 有效期需在 60 到 {OidcSettings.MaxAccessTokenLifetimeSeconds} 秒之间。");
        }

        if (await db.OidcResources.AnyAsync(x => x.Identifier == identifier, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_resource", "该资源标识符已被使用。");
        }

        var now = clock.UtcNow;
        var resource = new OidcResource
        {
            Id = Guid.CreateVersion7(),
            Identifier = identifier,
            DisplayName = input.DisplayName.Trim(),
            Description = Clean(input.Description),
            Enabled = input.Enabled,
            AccessTokenLifetimeSeconds = input.AccessTokenLifetimeSeconds,
            IncludeEmailClaim = input.IncludeEmailClaim,
            IncludeGroupsClaim = input.IncludeGroupsClaim,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.OidcResources.Add(resource);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_resource", "该资源标识符已被使用。");
        }

        await WriteAuditAsync("oidc.resource.created", actorId, actorName, resource.Id, cancellationToken);
        return await GetAsync(resource.Id, cancellationToken);
    }

    public async Task<ResourceDetail> UpdateAsync(
        Guid id,
        UpdateResourceInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var resource = await db.OidcResources.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                       ?? throw BusinessErrorException.NotFound("资源");

        OidcValidation.ValidateDisplayName(input.DisplayName, "资源名称");
        OidcValidation.ValidateDescription(input.Description);

        if (input.AccessTokenLifetimeSeconds is { } lifetime
            && (lifetime < 60 || lifetime > OidcSettings.MaxAccessTokenLifetimeSeconds))
        {
            throw BusinessErrorException.Invalid(
                "invalid_lifetime",
                $"access token 有效期需在 60 到 {OidcSettings.MaxAccessTokenLifetimeSeconds} 秒之间。");
        }

        var wasEnabled = resource.Enabled;
        resource.DisplayName = input.DisplayName.Trim();
        resource.Description = Clean(input.Description);
        resource.Enabled = input.Enabled;
        resource.AccessTokenLifetimeSeconds = input.AccessTokenLifetimeSeconds;
        resource.IncludeEmailClaim = input.IncludeEmailClaim;
        resource.IncludeGroupsClaim = input.IncludeGroupsClaim;
        resource.UpdatedAt = clock.UtcNow;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict("concurrency_conflict", "该资源已被他人修改，请刷新后重试。");
        }

        if (wasEnabled && !input.Enabled)
        {
            // 资源停用即撤销所有客户端绑定该资源的 refresh 族。
            await revocations.RevokeFamiliesByResourceAsync(
                resource.Identifier,
                cancellationToken,
                transaction.AsNpgsql());
        }

        await transaction.CommitAsync(cancellationToken);

        await WriteAuditAsync("oidc.resource.updated", actorId, actorName, resource.Id, cancellationToken);
        return await GetAsync(resource.Id, cancellationToken);
    }

    public async Task DeleteAsync(
        Guid id,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var resource = await db.OidcResources
                           .Include(x => x.Scopes)
                           .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                       ?? throw BusinessErrorException.NotFound("资源");

        if (resource.Scopes.Count > 0)
        {
            throw BusinessErrorException.Conflict("resource_has_scopes", "请先删除该资源下的 Scope。");
        }

        var referencedByClient = await db.OidcClientAllowedResources
            .AnyAsync(x => x.ResourceId == id, cancellationToken);
        if (referencedByClient)
        {
            throw BusinessErrorException.Conflict("resource_in_use", "该资源仍被客户端引用。");
        }

        var hasConsents = await db.OidcConsents.AnyAsync(x => x.ResourceId == id, cancellationToken);
        if (hasConsents)
        {
            throw BusinessErrorException.Conflict("resource_in_use", "该资源仍存在用户同意记录。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // 与网关配置写共用同一把 advisory lock：引用复查、撤销与删除在同一事务内，
        // 与路由创建的资源检查互相串行，消除“检查后创建引用”的竞态窗口。
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            new object[] { Mc609AdvisoryLocks.Configuration },
            cancellationToken);

        if (await db.GatewayRoutes.AsNoTracking()
                .AnyAsync(x => x.ResourceIdentifier == resource.Identifier, cancellationToken))
        {
            throw BusinessErrorException.Conflict("resource_in_use", "该资源仍被网关路由引用。");
        }

        await revocations.RevokeFamiliesByResourceAsync(
            resource.Identifier,
            cancellationToken,
            transaction.AsNpgsql());

        db.OidcResources.Remove(resource);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await WriteAuditAsync("oidc.resource.deleted", actorId, actorName, id, cancellationToken);
    }

    private async Task<Dictionary<Guid, int>> GetClientCountsAsync(CancellationToken cancellationToken)
    {
        var byResource = await db.OidcClientAllowedResources
            .AsNoTracking()
            .Select(x => new { x.ResourceId, x.ClientId })
            .ToListAsync(cancellationToken);

        var byScope = await (
                from allowed in db.OidcClientAllowedScopes.AsNoTracking()
                join scope in db.OidcScopes.AsNoTracking() on allowed.ScopeId equals scope.Id
                where scope.ResourceId != null
                select new { ResourceId = scope.ResourceId!.Value, allowed.ClientId })
            .ToListAsync(cancellationToken);

        return byResource
            .Concat(byScope)
            .GroupBy(x => x.ResourceId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.ClientId).Distinct().Count());
    }

    private static ResourceSummary ToSummary(OidcResource resource, int clientCount)
        => new(
            resource.Id,
            resource.Identifier,
            resource.DisplayName,
            resource.Enabled,
            resource.Scopes.Count,
            clientCount,
            resource.CreatedAt,
            resource.UpdatedAt);

    private static string? Clean(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private Task WriteAuditAsync(
        string action,
        Guid actorId,
        string? actorName,
        Guid targetId,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actorId,
            actorName,
            "oidc_resource",
            targetId.ToString(),
            null,
            null,
            cancellationToken);
}
