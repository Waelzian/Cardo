using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署内的路由。草稿保存不编译；检查引用、Scope 归属与阻断级冲突，
/// 前缀重叠与通配 Host 只作为警告返回。
/// </summary>
public sealed class RouteService(
    CardoDbContext db,
    DeploymentService deployments,
    IResourceCatalog catalog,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<RouteResponse>> ListAsync(
        Guid deploymentId,
        Guid? applicationId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var source = db.GatewayRoutes
            .Include(x => x.Application)
            .Include(x => x.UpstreamCluster)
            .Where(x => x.DeploymentId == deploymentId);

        if (applicationId is { } appId)
        {
            source = source.Where(x => x.ApplicationId == appId);
        }

        if (query.NormalizedSearch is { } search)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%")
                                       || EF.Functions.ILike(x.Path, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var routes = await source
            .OrderBy(x => x.Application!.Name)
            .ThenBy(x => x.Name)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var siblings = await db.GatewayRoutes
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        return new PagedResponse<RouteResponse>(
            routes.Select(x => ToResponse(db, x, siblings)).ToList(),
            total);
    }

    public async Task<RouteResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var route = await FindAsync(id, cancellationToken);
        var siblings = await db.GatewayRoutes
            .Where(x => x.DeploymentId == route.DeploymentId)
            .ToListAsync(cancellationToken);

        return ToResponse(db, route, siblings);
    }

    public async Task<RouteResponse> CreateAsync(
        Guid deploymentId,
        RouteUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var application = await db.GatewayApplications
                              .FirstOrDefaultAsync(x => x.Id == request.ApplicationId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("业务应用");

        if (application.DeploymentId != deploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_application", "应用不属于该部署。");
        }

        var cluster = await db.GatewayUpstreamClusters
                          .FirstOrDefaultAsync(x => x.Id == request.UpstreamClusterId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("上游集群");

        if (cluster.DeploymentId != deploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_cluster", "上游集群不属于该部署。");
        }

        var resource = await FindResourceAsync(application, cancellationToken);
        var values = RouteRules.Validate(request, application, cluster, resource);
        await EnsureNameAvailableAsync(application.Id, null, values.Name, cancellationToken);

        var siblings = await db.GatewayRoutes
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        RouteRules.EnsureNoBlockingConflict(deploymentId, null, values, siblings);

        var now = clock.UtcNow;
        var route = new GatewayRoute
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            ApplicationId = values.ApplicationId,
            UpstreamClusterId = values.UpstreamClusterId,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        Apply(route, values, now);
        db.GatewayRoutes.Add(route);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_route", "该应用下已存在同名路由。");
        }

        await WriteAuditAsync("gateway.route.created", route.Id, actor, cancellationToken);
        return await GetAsync(route.Id, cancellationToken);
    }

    public async Task<RouteResponse> UpdateAsync(
        Guid id,
        UpdateRouteRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var route = await FindAsync(id, cancellationToken);
        var application = await db.GatewayApplications
                              .FirstOrDefaultAsync(x => x.Id == request.Route.ApplicationId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("业务应用");

        if (application.DeploymentId != route.DeploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_application", "应用不属于该部署。");
        }

        var cluster = await db.GatewayUpstreamClusters
                          .FirstOrDefaultAsync(x => x.Id == request.Route.UpstreamClusterId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("上游集群");

        if (cluster.DeploymentId != route.DeploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_cluster", "上游集群不属于该部署。");
        }

        var resource = await FindResourceAsync(application, cancellationToken);
        var values = RouteRules.Validate(request.Route, application, cluster, resource);
        await EnsureNameAvailableAsync(application.Id, id, values.Name, cancellationToken);

        var siblings = await db.GatewayRoutes
            .Where(x => x.DeploymentId == route.DeploymentId)
            .ToListAsync(cancellationToken);

        RouteRules.EnsureNoBlockingConflict(route.DeploymentId, id, values, siblings);

        RowVersion.Apply(db, route, request.Version);
        Apply(route, values, clock.UtcNow);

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
            throw BusinessErrorException.Conflict("duplicate_route", "该应用下已存在同名路由。");
        }

        await WriteAuditAsync("gateway.route.updated", route.Id, actor, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var route = await FindAsync(id, cancellationToken);
        db.GatewayRoutes.Remove(route);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.route.deleted", id, actor, cancellationToken);
    }

    internal async Task<GatewayRoute> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayRoutes
               .Include(x => x.Application)
               .Include(x => x.UpstreamCluster)
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("路由");

    private async Task<CatalogResource?> FindResourceAsync(
        GatewayApplication application,
        CancellationToken cancellationToken)
    {
        if (application.ResourceIdentifier is null)
        {
            return null;
        }

        return await catalog.FindAsync(application.ResourceIdentifier, cancellationToken);
    }

    private async Task EnsureNameAvailableAsync(
        Guid applicationId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayRoutes.AnyAsync(
            x => x.ApplicationId == applicationId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_route", "该应用下已存在同名路由。");
        }
    }

    private static void Apply(GatewayRoute route, RouteValues values, DateTimeOffset now)
    {
        route.ApplicationId = values.ApplicationId;
        route.UpstreamClusterId = values.UpstreamClusterId;
        route.Name = values.Name;
        route.Description = values.Description;
        route.Hosts = [.. values.Hosts];
        route.Path = values.Path;
        route.PathType = values.PathType;
        route.Methods = [.. values.Methods];
        route.Priority = values.Priority;
        route.Protection = values.Protection;
        route.RequiredScopes = [.. values.RequiredScopes];
        route.Plugins = RouteRules.SerializePlugins(values.Plugins);
        route.UpdatedAt = now;
    }

    private static RouteResponse ToResponse(
        CardoDbContext db,
        GatewayRoute route,
        IReadOnlyList<GatewayRoute> siblings)
    {
        var plugins = JsonNode.Parse(route.Plugins) as JsonObject ?? [];
        var values = new RouteValues(
            route.Name,
            route.Description,
            route.Hosts.ToHashSet(StringComparer.OrdinalIgnoreCase),
            route.Path,
            route.PathType,
            route.Methods.ToHashSet(StringComparer.OrdinalIgnoreCase),
            route.Priority,
            route.Protection,
            [.. route.RequiredScopes],
            plugins,
            route.ApplicationId,
            route.UpstreamClusterId);

        return new RouteResponse(
            route.Id,
            route.DeploymentId,
            route.ApplicationId,
            route.Application?.Name ?? string.Empty,
            route.Name,
            route.Description,
            route.Hosts,
            route.Path,
            route.PathType,
            route.Methods,
            route.Priority,
            route.Protection,
            route.RequiredScopes,
            route.UpstreamClusterId,
            route.UpstreamCluster?.Name ?? string.Empty,
            plugins,
            route.Enabled,
            RouteRules.Warnings(values, route.Id, siblings),
            route.CreatedAt,
            route.UpdatedAt,
            RowVersion.Read(db, route));
    }

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_route",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
