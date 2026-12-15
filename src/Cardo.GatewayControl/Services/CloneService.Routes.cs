using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class CloneService
{
    private async Task<(int Count, Dictionary<Guid, Guid> Map)> CopyRoutesAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        Dictionary<Guid, Guid> clusterMap,
        Dictionary<Guid, Guid> applicationMap,
        Dictionary<Guid, Guid> certificateMap,
        Dictionary<Guid, Guid> consumerMap,
        Dictionary<Guid, Guid> groupMap,
        PluginSchemaSet schemas,
        CancellationToken cancellationToken)
    {
        var routes = await db.GatewayRoutes
            .Include(x => x.ConsumerBindings)
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var routeMap = new Dictionary<Guid, Guid>();

        foreach (var route in routes)
        {
            if (!applicationMap.TryGetValue(route.ApplicationId, out var applicationId))
            {
                throw BusinessErrorException.Conflict(
                    "source_config_invalid",
                    "源部署存在失效的应用引用，请先修复后再克隆。");
            }

            var newId = Guid.CreateVersion7();
            routeMap[route.Id] = newId;
            var split = RouteModelJson.ParseTrafficSplit(route.TrafficSplit);
            var remappedSplit = new TrafficSplitSpec(split.Rules
                .Select(rule => new TrafficSplitRuleSpec(
                    rule.Conditions,
                    rule.Targets
                        .Where(target => clusterMap.ContainsKey(target.ClusterId))
                        .Select(target => new TrafficSplitTargetSpec(
                            clusterMap[target.ClusterId],
                            target.Weight))
                        .ToList()))
                .ToList());

            var copy = new GatewayRoute
            {
                Id = newId,
                DeploymentId = targetId,
                ApplicationId = applicationId,
                Kind = route.Kind,
                Name = route.Name,
                Description = route.Description,
                Hosts = [.. route.Hosts],
                Paths = route.Paths,
                Vars = route.Vars,
                RemoteAddrs = [.. route.RemoteAddrs],
                Methods = [.. route.Methods],
                MethodScopes = route.MethodScopes,
                Priority = route.Priority,
                EnableWebsocket = route.EnableWebsocket,
                Protection = route.Protection,
                UpstreamClusterId = route.UpstreamClusterId is { } clusterId
                    ? clusterMap.GetValueOrDefault(clusterId)
                    : null,
                TrafficSplit = RouteModelJson.SerializeTrafficSplit(remappedSplit),
                ServerAddr = route.ServerAddr,
                ServerPort = route.ServerPort,
                RemoteAddr = route.RemoteAddr,
                Sni = route.Sni,
                Snis = [.. route.Snis],
                TlsPassthrough = route.TlsPassthrough,
                Plugins = route.Plugins,
                Enabled = route.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            };

            foreach (var binding in route.ConsumerBindings)
            {
                if (binding.ConsumerId is { } consumerId
                    && consumerMap.TryGetValue(consumerId, out var newConsumerId))
                {
                    copy.ConsumerBindings.Add(new GatewayRouteConsumerBinding
                    {
                        Id = Guid.CreateVersion7(),
                        RouteId = newId,
                        ConsumerId = newConsumerId,
                    });
                }
                else if (binding.ConsumerGroupId is { } groupId
                         && groupMap.TryGetValue(groupId, out var newGroupId))
                {
                    copy.ConsumerBindings.Add(new GatewayRouteConsumerBinding
                    {
                        Id = Guid.CreateVersion7(),
                        RouteId = newId,
                        ConsumerGroupId = newGroupId,
                    });
                }
            }

            await pluginSecrets.CopyAsync(
                sourceId,
                targetId,
                "route",
                route.Id.ToString(),
                newId.ToString(),
                RouteModelJson.ParsePlugins(route.Plugins),
                schemas.Select(route.Kind == RouteKinds.Stream),
                cancellationToken);

            db.GatewayRoutes.Add(copy);
        }

        return (routes.Count, routeMap);
    }
}
