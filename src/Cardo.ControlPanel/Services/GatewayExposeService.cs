using System.Text.Json;
using Cardo.ControlPanel.Contracts;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.ControlPanel.Services;

/// <summary>
/// 网关联动：跨 GatewayControl 与节点台账创建上游与路由，并记录来源标签。
/// 本服务不直读 ServerControl 的会话，只用控制面节点台账里的网络地址。
/// </summary>
public sealed class GatewayExposeService(
    CardoDbContext db,
    ApplicationService applications,
    ClusterService clusters,
    RouteService routes,
    ReleaseService releases,
    AuditEventWriter audit,
    ILogger<GatewayExposeService> logger)
{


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
            .Where(x => x.SourceType == sourceType && x.SourceId == sourceId)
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
                        .FirstOrDefaultAsync(x => x.Id == routeId, cancellationToken)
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

    private async Task<string> ResolveUpstreamHostAsync(
        ExposeToGatewayRequest request,
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        switch (request.NetworkMode)
        {
            case "same-host":
                return "host.docker.internal";

            case "custom":
                return request.UpstreamHost!.Trim();

            case "lan":
            case "tunnel":
            case "public":
            {
                var serverId = request.ServerId
                               ?? throw BusinessErrorException.InvalidField(
                                   "server_required",
                                   "serverId",
                                   "按网络地址暴露时必须提供服务节点。");

                var server = await db.Servers
                                 .AsNoTracking()
                                 .FirstOrDefaultAsync(
                                     x => x.Id == serverId && x.DeletedAt == null,
                                     cancellationToken)
                             ?? throw BusinessErrorException.NotFound("服务器节点");

                var host = request.NetworkMode switch
                {
                    "lan" => server.PrivateIp,
                    "tunnel" => server.TunnelIp,
                    _ => server.PublicIp,
                };

                if (string.IsNullOrWhiteSpace(host))
                {
                    throw BusinessErrorException.InvalidField(
                        "network_address_missing",
                        "networkMode",
                        "节点没有配置对应的网络地址。");
                }

                return host.Trim();
            }

            default:
                throw BusinessErrorException.InvalidField(
                    "network_mode_invalid",
                    "networkMode",
                    "网络模式不合法。");
        }
    }

    private async Task<ApplicationResponse> EnsureApplicationAsync(
        ExposeToGatewayRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var name = request.ApplicationName.Trim();
        var existing = await applications.ListAsync(
            request.GatewayDeploymentId,
            new PageQuery(1, 100, name),
            cancellationToken);

        var application = existing.Items.FirstOrDefault(x => x.Name == name);
        if (application is null)
        {
            return await applications.CreateAsync(
                request.GatewayDeploymentId,
                new CreateApplicationRequest(
                    name,
                    $"由 {request.SourceType ?? "node"} 一键暴露创建",
                    request.ResourceIdentifier,
                    true),
                actor,
                cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(request.ResourceIdentifier)
            && application.ResourceIdentifier != request.ResourceIdentifier)
        {
            return await applications.UpdateAsync(
                application.Id,
                new UpdateApplicationRequest(
                    application.Name,
                    application.Description,
                    request.ResourceIdentifier,
                    application.Enabled,
                    application.Version ?? string.Empty),
                actor,
                cancellationToken);
        }

        return application;
    }

    private async Task TagSourceAsync(
        Guid routeId,
        string? sourceType,
        string? sourceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sourceType) || string.IsNullOrWhiteSpace(sourceId))
        {
            return;
        }

        await db.GatewayRoutes
            .Where(x => x.Id == routeId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.SourceType, sourceType.Trim().ToLowerInvariant())
                    .SetProperty(x => x.SourceId, sourceId.Trim()),
                cancellationToken);
    }

    private async Task<(bool Published, Guid? ReleaseId, string? Warning)> TryPublishAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        try
        {
            var release = await releases.CreateAsync(
                deploymentId,
                new CreateReleaseRequest("一键暴露自动发布"),
                actor,
                cancellationToken);
            return (true, release.Id, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "一键暴露后自动发布失败：{DeploymentId}", deploymentId);
            return (false, null, ex.GetBaseException().Message);
        }
    }
}
