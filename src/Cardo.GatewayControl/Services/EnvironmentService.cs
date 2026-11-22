using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>环境只做分组与阶段标签；删除为软删除，要求没有未删除的部署。</summary>
public sealed class EnvironmentService(CardoDbContext db, AuditEventWriter audit, IClock clock)
{
    public async Task<PagedResponse<EnvironmentResponse>> ListAsync(
        PageQuery query,
        CancellationToken cancellationToken)
    {
        var page = query.NormalizedPage;
        var pageSize = query.NormalizedPageSize;
        var search = query.NormalizedSearch;

        var source = db.ControlEnvironments.Where(x => x.DeletedAt == null);

        if (search is not null)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%")
                                       || (x.Description != null && EF.Functions.ILike(x.Description, $"%{search}%")));
        }

        var total = await source.CountAsync(cancellationToken);
        var environments = await source
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var ids = environments.Select(x => x.Id).ToList();
        var counts = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => ids.Contains(x.EnvironmentId) && x.DeletedAt == null)
            .GroupBy(x => x.EnvironmentId)
            .Select(g => new { EnvironmentId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.EnvironmentId, x => x.Count, cancellationToken);

        return new PagedResponse<EnvironmentResponse>(
            environments.Select(x => ToResponse(db, x, counts.GetValueOrDefault(x.Id))).ToList(),
            total);
    }

    public async Task<EnvironmentResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var environment = await FindAsync(id, cancellationToken);
        var count = await db.GatewayDeployments
            .CountAsync(x => x.EnvironmentId == id && x.DeletedAt == null, cancellationToken);

        return ToResponse(db, environment, count);
    }

    public async Task<EnvironmentResponse> CreateAsync(
        CreateEnvironmentRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.RequiredText(request.Name, 100, "环境名称");

        var environment = new ControlEnvironment
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Description = GatewayValidation.OptionalText(request.Description, 500, "环境描述"),
            SortOrder = request.SortOrder,
            CreatedAt = clock.UtcNow,
            UpdatedAt = clock.UtcNow,
            CreatedBy = actor.Id,
        };

        db.ControlEnvironments.Add(environment);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_environment", "环境名称已被使用。");
        }

        await WriteAuditAsync("gateway.environment.created", environment.Id, actor, cancellationToken);
        await db.Entry(environment).ReloadAsync(cancellationToken);
        return ToResponse(db, environment, 0);
    }

    public async Task<EnvironmentResponse> UpdateAsync(
        Guid id,
        UpdateEnvironmentRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var environment = await FindAsync(id, cancellationToken);
        var name = GatewayValidation.RequiredText(request.Name, 100, "环境名称");

        RowVersion.Apply(db, environment, request.Version);
        environment.Name = name;
        environment.Description = GatewayValidation.OptionalText(request.Description, 500, "环境描述");
        environment.SortOrder = request.SortOrder;
        environment.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_environment", "环境名称已被使用。");
        }

        await WriteAuditAsync("gateway.environment.updated", environment.Id, actor, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var environment = await FindAsync(id, cancellationToken);

        if (await db.GatewayDeployments.AnyAsync(
                x => x.EnvironmentId == id && x.DeletedAt == null,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "environment_has_deployments",
                "请先删除该环境下的全部网关部署。");
        }

        environment.DeletedAt = clock.UtcNow;
        environment.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.environment.deleted", environment.Id, actor, cancellationToken);
    }

    internal async Task<ControlEnvironment> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.ControlEnvironments
               .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("环境");

    private static EnvironmentResponse ToResponse(
        CardoDbContext db,
        ControlEnvironment environment,
        int deploymentCount)
        => new(
            environment.Id,
            environment.Name,
            environment.Description,
            environment.SortOrder,
            deploymentCount,
            environment.CreatedAt,
            environment.UpdatedAt,
            RowVersion.Read(db, environment));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_environment",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
