using System.Text.Json;
using Cardo.ControlPanel.Contracts;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.ControlPanel.Services;

/// <summary>
/// 网关联动：跨 GatewayControl 与节点台账创建上游与路由，并记录来源标签。
/// 本服务不直读 ServerControl 的会话，只用控制面节点台账里的网络地址。
/// </summary>
public sealed partial class GatewayExposeService
{
    private readonly CardoDbContext db;
    private readonly ApplicationService applications;
    private readonly ClusterService clusters;
    private readonly RouteService routes;
    private readonly ReleaseService releases;
    private readonly AuditEventWriter audit;
    private readonly IEnvironmentContext envContext;
    private readonly ILogger<GatewayExposeService> logger;

    public GatewayExposeService(
        CardoDbContext db,
        ApplicationService applications,
        ClusterService clusters,
        RouteService routes,
        ReleaseService releases,
        AuditEventWriter audit,
        IEnvironmentContext envContext,
        ILogger<GatewayExposeService> logger)
    {
        this.db = db;
        this.applications = applications;
        this.clusters = clusters;
        this.routes = routes;
        this.releases = releases;
        this.audit = audit;
        this.envContext = envContext;
        this.logger = logger;
    }

    public async Task<GatewayExposureResponse> ExposeAsync(
        ExposeToGatewayRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        GatewayExposeRules.Validate(request);

        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(x => x.Id == request.GatewayDeploymentId, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var upstreamHost = await ResolveUpstreamHostAsync(request, deployment, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var application = await EnsureApplicationAsync(request, actor, cancellationToken);
        var cluster = await clusters.CreateAsync(
            request.GatewayDeploymentId,
            GatewayExposeRules.BuildCluster(request, upstreamHost),
            actor,
            cancellationToken);

        await clusters.CreateDestinationAsync(
            cluster.Id,
            new CreateDestinationRequest(upstreamHost, request.TargetPort, 1, true),
            actor,
            cancellationToken);

        var route = await routes.CreateAsync(
            request.GatewayDeploymentId,
            GatewayExposeRules.BuildRoute(request, application.Id, cluster.Id),
            actor,
            cancellationToken);

        await TagSourceAsync(route.Id, request.SourceType, request.SourceId, cancellationToken);

        await audit.WriteAsync(
            "gateway.expose.created",
            actor.Id,
            actor.Name,
            "gateway_route",
            route.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                request.GatewayDeploymentId,
                request.SourceType,
                request.SourceId,
                upstream = $"{upstreamHost}:{request.TargetPort}",
                request.AuthMode,
            }),
            actor.IpAddress,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var (published, releaseId, warning) = await TryPublishAsync(
            request.GatewayDeploymentId,
            actor,
            cancellationToken);

        return new GatewayExposureResponse(
            request.GatewayDeploymentId,
            application.Id,
            cluster.Id,
            route.Id,
            route.Name,
            upstreamHost,
            request.TargetPort,
            GatewayExposeRules.BuildAccessUrl(request),
            published,
            releaseId,
            warning);
    }

    public async Task<GatewayExposureListResponse> ListAsync(
        string sourceType,
        string sourceId,
        CancellationToken cancellationToken)
    {
        var routes = await db.GatewayRoutes
            .AsNoTracking()
            .Include(x => x.Application)
            .Include(x => x.UpstreamCluster)
            .Where(x => x.EnvironmentId == envContext.EnvironmentId
                        && x.SourceType == sourceType
                        && x.SourceId == sourceId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        var clusterIds = routes
            .Where(x => x.UpstreamClusterId != null)
            .Select(x => x.UpstreamClusterId!.Value)
            .Distinct()
            .ToList();

        var destinations = await db.GatewayDestinations
            .AsNoTracking()
            .Where(x => clusterIds.Contains(x.ClusterId) && x.Enabled)
            .ToListAsync(cancellationToken);

        var items = routes.Select(route =>
        {
            var destination = destinations.FirstOrDefault(x => x.ClusterId == route.UpstreamClusterId);
            var paths = JsonSerializer.Deserialize<List<RoutePathDefinition>>(route.Paths, JsonWeb) ?? [];

            return new GatewayExposureItem(
                route.DeploymentId,
                route.Id,
                route.Name,
                route.ApplicationId,
                route.Application?.Name ?? string.Empty,
                route.Kind,
                route.Hosts,
                paths.Select(x => x.Value).ToList(),
                destination?.Host ?? string.Empty,
                destination?.Port ?? 0,
                route.ServerPort,
                route.Protection,
                route.SourceType,
                route.SourceId,
                route.Enabled,
                route.CreatedAt);
        }).ToList();

        return new GatewayExposureListResponse(items);
    }

    public async Task RemoveAsync(Guid routeId, Actor actor, CancellationToken cancellationToken)
    {
        var route = await db.GatewayRoutes
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            x => x.Id == routeId && x.EnvironmentId == envContext.EnvironmentId,
                            cancellationToken)
                    ?? throw BusinessErrorException.NotFound("网关路由");

        await routes.DeleteAsync(routeId, actor, cancellationToken);

        await audit.WriteAsync(
            "gateway.expose.removed",
            actor.Id,
            actor.Name,
            "gateway_route",
            routeId.ToString(),
            JsonSerializer.Serialize(new { route.DeploymentId, route.SourceType, route.SourceId }),
            actor.IpAddress,
            cancellationToken);

        await TryPublishAsync(route.DeploymentId, actor, cancellationToken);
    }

    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);
}
