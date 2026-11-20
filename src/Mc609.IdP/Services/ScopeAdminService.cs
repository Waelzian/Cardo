using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Stores;
using Mc609.Platform;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Services;

/// <summary>Scope 管理。名称为全局唯一且创建后不可变；平台内置 Scope 不可编辑或删除。</summary>
public sealed class ScopeAdminService(
    Mc609DbContext db,
    TokenRevocationStore revocations,
    AuditLogWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<ScopeInfo>> ListPlatformAsync(CancellationToken cancellationToken)
    {
        var ids = await db.OidcScopes
            .AsNoTracking()
            .Where(x => x.ResourceId == null)
            .OrderBy(x => x.Name)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        return await BuildInfosAsync(ids, cancellationToken);
    }

    public async Task<IReadOnlyList<ScopeInfo>> ListAllAsync(CancellationToken cancellationToken)
    {
        var ids = await db.OidcScopes
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        return await BuildInfosAsync(ids, cancellationToken);
    }

    public async Task<IReadOnlyList<ScopeInfo>> ListForResourceAsync(
        Guid resourceId,
        CancellationToken cancellationToken)
    {
        if (!await db.OidcResources.AnyAsync(x => x.Id == resourceId, cancellationToken))
        {
            throw BusinessErrorException.NotFound("资源");
        }

        var ids = await db.OidcScopes
            .AsNoTracking()
            .Where(x => x.ResourceId == resourceId)
            .OrderBy(x => x.Name)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        return await BuildInfosAsync(ids, cancellationToken);
    }

    public async Task<IReadOnlyList<ScopeInfo>> BuildInfosAsync(
        IReadOnlyCollection<Guid> scopeIds,
        CancellationToken cancellationToken)
    {
        if (scopeIds.Count == 0)
        {
            return [];
        }

        var rows = await db.OidcScopes
            .AsNoTracking()
            .Include(x => x.Resource)
            .Where(x => scopeIds.Contains(x.Id))
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var counts = await GetClientCountsAsync(scopeIds, cancellationToken);

        return rows
            .Select(x => new ScopeInfo(
                x.Id,
                x.Name,
                x.DisplayName,
                x.Description,
                x.IsBuiltin,
                x.ResourceId,
                counts.TryGetValue(x.Id, out var count) ? count : 0,
                x.CreatedAt))
            .ToList();
    }

    public async Task<ScopeInfo> CreateAsync(
        Guid resourceId,
        CreateScopeInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var resource = await db.OidcResources
                           .AsNoTracking()
                           .FirstOrDefaultAsync(x => x.Id == resourceId, cancellationToken)
                       ?? throw BusinessErrorException.NotFound("资源");

        if (!resource.Enabled)
        {
            throw BusinessErrorException.Invalid("resource_disabled", "不能给已停用的资源新增 Scope。");
        }

        var name = input.Name.Trim();
        OidcValidation.ValidateScopeName(name);
        OidcValidation.ValidateDisplayName(input.DisplayName, "Scope 名称");
        OidcValidation.ValidateDescription(input.Description);

        if (await db.OidcScopes.AnyAsync(x => x.Name == name, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_scope", "该 Scope 名已被使用。");
        }

        var now = clock.UtcNow;
        var scope = new OidcScope
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            ResourceId = resourceId,
            DisplayName = input.DisplayName.Trim(),
            Description = Clean(input.Description),
            IsBuiltin = false,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.OidcScopes.Add(scope);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_scope", "该 Scope 名已被使用。");
        }

        await WriteAuditAsync("oidc.scope.created", actorId, actorName, scope.Id, cancellationToken);
        return (await BuildInfosAsync([scope.Id], cancellationToken)).Single();
    }

    public async Task<ScopeInfo> UpdateAsync(
        Guid scopeId,
        UpdateScopeInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var scope = await db.OidcScopes.FirstOrDefaultAsync(x => x.Id == scopeId, cancellationToken)
                    ?? throw BusinessErrorException.NotFound("Scope");

        if (scope.IsBuiltin)
        {
            throw BusinessErrorException.Invalid("builtin_scope", "平台内置 Scope 不可修改。");
        }

        OidcValidation.ValidateDisplayName(input.DisplayName, "Scope 名称");
        OidcValidation.ValidateDescription(input.Description);

        scope.DisplayName = input.DisplayName.Trim();
        scope.Description = Clean(input.Description);
        scope.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict("concurrency_conflict", "该 Scope 已被他人修改，请刷新后重试。");
        }

        await WriteAuditAsync("oidc.scope.updated", actorId, actorName, scope.Id, cancellationToken);
        return (await BuildInfosAsync([scope.Id], cancellationToken)).Single();
    }

    /// <summary>
    /// 删除 Scope。所有携带该 Scope 的 refresh 族立即撤销，新的授权请求不再能申请。
    /// </summary>
    public async Task DeleteAsync(
        Guid scopeId,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var scope = await db.OidcScopes.FirstOrDefaultAsync(x => x.Id == scopeId, cancellationToken)
                    ?? throw BusinessErrorException.NotFound("Scope");

        if (scope.IsBuiltin)
        {
            throw BusinessErrorException.Invalid("builtin_scope", "平台内置 Scope 不可删除。");
        }

        var referenced = await db.OidcClientAllowedScopes
            .AnyAsync(x => x.ScopeId == scopeId, cancellationToken);
        if (referenced)
        {
            throw BusinessErrorException.Conflict("scope_in_use", "该 Scope 仍被客户端引用。");
        }

        var consents = await db.OidcConsents
            .Where(x => x.ScopeName == scope.Name)
            .ToListAsync(cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // 与网关配置写共用同一把 advisory lock：引用复查、撤销与删除在同一事务内，
        // 与路由创建的 Scope 检查互相串行，消除“检查后创建引用”的竞态窗口。
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            new object[] { Mc609AdvisoryLocks.Configuration },
            cancellationToken);

        if (await db.GatewayRoutes.AsNoTracking()
                .AnyAsync(x => x.RequiredScopes.Contains(scope.Name), cancellationToken))
        {
            throw BusinessErrorException.Conflict("scope_in_use", "该 Scope 仍被网关路由引用。");
        }

        await revocations.RevokeFamiliesByScopeAsync(
            scope.Name,
            cancellationToken,
            transaction.AsNpgsql());

        db.OidcConsents.RemoveRange(consents);
        db.OidcScopes.Remove(scope);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await WriteAuditAsync("oidc.scope.deleted", actorId, actorName, scope.Id, cancellationToken);
    }

    private async Task<Dictionary<Guid, int>> GetClientCountsAsync(
        IReadOnlyCollection<Guid> scopeIds,
        CancellationToken cancellationToken)
    {
        var rows = await db.OidcClientAllowedScopes
            .AsNoTracking()
            .Where(x => scopeIds.Contains(x.ScopeId))
            .Select(x => new { x.ScopeId, x.ClientId })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.ScopeId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.ClientId).Distinct().Count());
    }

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
            "oidc_scope",
            targetId.ToString(),
            null,
            null,
            cancellationToken);
}
