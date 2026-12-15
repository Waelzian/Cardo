using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Models;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署内的路由（HTTP 与 L4）。草稿保存不编译；检查 kind 字段组、引用、Scope、
/// 绑定、分流与阻断级冲突，前缀重叠与通配 Host 作为警告返回。
/// </summary>
public sealed class RouteService(
    CardoDbContext db,
    DeploymentService deployments,
    RouteBindingService bindings,
    PluginSecretService pluginSecrets,
    PluginPolicyService pluginPolicies,
    IResourceCatalog catalog,
    ICertificateQuery certificates,
    AuditEventWriter audit,
    IClock clock,
    ILogger<RouteService> logger)
{
    public async Task<PagedResponse<RouteResponse>> ListAsync(
        Guid deploymentId,
        Guid? applicationId,
        string? kind,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var source = db.GatewayRoutes
            .Include(x => x.Application)
            .Include(x => x.UpstreamCluster)
            .Include(x => x.ConsumerBindings)
                .ThenInclude(x => x.Consumer)
            .Include(x => x.ConsumerBindings)
                .ThenInclude(x => x.ConsumerGroup)
            .Where(x => x.DeploymentId == deploymentId);

        if (applicationId is { } appId)
        {
            source = source.Where(x => x.ApplicationId == appId);
        }

        if (!string.IsNullOrWhiteSpace(kind))
        {
            source = source.Where(x => x.Kind == kind);
        }

        if (query.NormalizedSearch is { } search)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%")
                                       || EF.Functions.ILike(x.Paths, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var routes = await source
            .OrderBy(x => x.Application!.Name)
            .ThenBy(x => x.Name)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var siblings = await LoadSiblingsAsync(deploymentId, cancellationToken);
        var serverSnis = await LoadServerSnisAsync(deploymentId, cancellationToken);

        return new PagedResponse<RouteResponse>(
            routes.Select(x => RouteResponseMapper.ToResponse(db, x, siblings, serverSnis)).ToList(),
            total);
    }

    public async Task<RouteResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var route = await FindAsync(id, cancellationToken);
        var siblings = await LoadSiblingsAsync(route.DeploymentId, cancellationToken);
        var serverSnis = await LoadServerSnisAsync(route.DeploymentId, cancellationToken);
        return RouteResponseMapper.ToResponse(db, route, siblings, serverSnis);
    }

    public async Task<RouteResponse> CreateAsync(
        Guid deploymentId,
        RouteUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);

        var application = await db.GatewayApplications
                              .FirstOrDefaultAsync(x => x.Id == request.ApplicationId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("业务应用");

        if (application.DeploymentId != deploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_application", "应用不属于该部署。");
        }

        var cluster = await FindClusterAsync(request.UpstreamClusterId, deploymentId, cancellationToken);
        var resource = await FindResourceAsync(application, cancellationToken);
        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);
        var schemas = new PluginSchemaSet(policy.HttpSchemas, policy.StreamSchemas);
        var values = RouteRules.Validate(
            request,
            application,
            cluster,
            resource,
            schemas,
            policy,
            deployment.IdentityMode);

        await EnsureNameAvailableAsync(application.Id, null, values.Name, cancellationToken);

        var siblings = await LoadSiblingsAsync(deploymentId, cancellationToken);
        RouteRules.EnsureNoBlockingConflict(null, values, siblings, request.Enabled);

        var now = clock.UtcNow;
        var route = new GatewayRoute
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        Apply(route, values, now);
        route.Enabled = request.Enabled;
        await bindings.ReplaceAsync(route, values.ConsumerBinding, cancellationToken);
        await pluginSecrets.PrepareAsync(
            deploymentId,
            "route",
            route.Id.ToString(),
            values.Plugins,
            schemas.Select(values.Kind == RouteKinds.Stream),
            request.ClearPluginSecrets,
            cancellationToken,
            policy,
            values.Kind == RouteKinds.Stream ? PluginPositions.Stream : PluginPositions.Route);
        route.Plugins = RouteRules.SerializePlugins(values.Plugins);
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
        var deployment = await deployments.FindAsync(route.DeploymentId, cancellationToken);

        var application = await db.GatewayApplications
                              .FirstOrDefaultAsync(x => x.Id == request.Route.ApplicationId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("业务应用");

        if (application.DeploymentId != route.DeploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_application", "应用不属于该部署。");
        }

        var cluster = await FindClusterAsync(request.Route.UpstreamClusterId, route.DeploymentId, cancellationToken);
        var resource = await FindResourceAsync(application, cancellationToken);
        var policy = await pluginPolicies.GetAsync(route.DeploymentId, cancellationToken);
        var schemas = new PluginSchemaSet(policy.HttpSchemas, policy.StreamSchemas);
        var values = RouteRules.Validate(
            request.Route,
            application,
            cluster,
            resource,
            schemas,
            policy,
            deployment.IdentityMode);

        await EnsureNameAvailableAsync(application.Id, id, values.Name, cancellationToken);

        var siblings = await LoadSiblingsAsync(route.DeploymentId, cancellationToken);
        RouteRules.EnsureNoBlockingConflict(id, values, siblings, request.Route.Enabled);

        RowVersion.Apply(db, route, request.Version);
        Apply(route, values, clock.UtcNow);
        route.Enabled = request.Route.Enabled;
        await bindings.ReplaceAsync(route, values.ConsumerBinding, cancellationToken);
        await pluginSecrets.PrepareAsync(
            route.DeploymentId,
            "route",
            route.Id.ToString(),
            values.Plugins,
            schemas.Select(values.Kind == RouteKinds.Stream),
            request.Route.ClearPluginSecrets,
            cancellationToken,
            policy,
            values.Kind == RouteKinds.Stream ? PluginPositions.Stream : PluginPositions.Route);
        route.Plugins = RouteRules.SerializePlugins(values.Plugins);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            logger.LogWarning(
                ex,
                "路由 {RouteId} 并发冲突：{Entities}",
                id,
                string.Join(
                    ",",
                    ex.Entries.Select(x => $"{x.Metadata.ClrType.Name}:{x.State}:{string.Join("|", x.Properties.Where(p => p.Metadata.IsPrimaryKey()).Select(p => p.CurrentValue))}")));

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
        await deployments.FindAsync(route.DeploymentId, cancellationToken);
        db.GatewayRouteConsumerBindings.RemoveRange(route.ConsumerBindings);
        db.GatewayRoutes.Remove(route);
        await ResourcePatchCleanup.RemoveAsync(
            db,
            route.DeploymentId,
            route.Kind == RouteKinds.Stream ? SnapshotResourceKinds.StreamRoute : SnapshotResourceKinds.Route,
            route.Id.ToString(),
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.route.deleted", id, actor, cancellationToken);
    }

    internal async Task<GatewayRoute> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayRoutes
               .Include(x => x.Application)
               .Include(x => x.UpstreamCluster)
               .Include(x => x.ConsumerBindings)
                   .ThenInclude(x => x.Consumer)
               .Include(x => x.ConsumerBindings)
                   .ThenInclude(x => x.ConsumerGroup)
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("路由");

    private async Task<GatewayUpstreamCluster> FindClusterAsync(
        Guid? clusterId,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        if (clusterId is null)
        {
            throw BusinessErrorException.Invalid("invalid_cluster", "路由必须选择上游集群。");
        }

        var cluster = await db.GatewayUpstreamClusters
                          .Include(x => x.Destinations)
                          .FirstOrDefaultAsync(x => x.Id == clusterId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("上游集群");

        if (cluster.DeploymentId != deploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_cluster", "上游集群不属于该部署。");
        }

        return cluster;
    }

    private async Task<IReadOnlyList<GatewayRoute>> LoadSiblingsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayRoutes
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

    private async Task<IReadOnlyList<string>> LoadServerSnisAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var bindings = await db.GatewayCertificateBindings
            .Where(x => x.DeploymentId == deploymentId && x.Usage == CertificateUsages.Server)
            .ToListAsync(cancellationToken);

        var descriptors = await certificates.FindManyAsync(
            bindings.Select(x => x.CertificateId).Distinct().ToList(),
            cancellationToken);

        var now = clock.UtcNow;

        return bindings
            .Where(x => x.AppliedMaterialVersion > 0 || x.Status == CertificateBindingStatuses.Applied)
            .Where(x => descriptors.TryGetValue(x.CertificateId, out var certificate)
                        && (certificate.Status is CertificateStatuses.Issued or CertificateStatuses.Expiring)
                        && (certificate.ExpiresAt is null || certificate.ExpiresAt > now))
            .SelectMany(x => x.Snis)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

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
        route.Kind = values.Kind;
        route.ApplicationId = values.ApplicationId;
        route.UpstreamClusterId = values.UpstreamClusterId;
        route.Name = values.Name;
        route.Description = values.Description;
        route.Hosts = [.. values.Hosts];
        route.Paths = RouteModelJson.SerializePaths(values.Paths);
        route.Vars = RouteModelJson.SerializeConditions(values.Vars);
        route.RemoteAddrs = [.. values.RemoteAddrs];
        route.Methods = [.. values.Methods];
        route.MethodScopes = RouteModelJson.SerializeMethodScopes(values.MethodScopes);
        route.Priority = values.Priority;
        route.EnableWebsocket = values.EnableWebsocket;
        route.Protection = values.Protection;
        route.TrafficSplit = RouteModelJson.SerializeTrafficSplit(values.TrafficSplit);
        route.ServerAddr = values.ServerAddr;
        route.ServerPort = values.ServerPort;
        route.RemoteAddr = values.RemoteAddr;
        route.Sni = values.Sni;
        route.Snis = [.. values.Snis];
        route.TlsPassthrough = values.TlsPassthrough;
        route.Enabled = true;
        route.UpdatedAt = now;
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
