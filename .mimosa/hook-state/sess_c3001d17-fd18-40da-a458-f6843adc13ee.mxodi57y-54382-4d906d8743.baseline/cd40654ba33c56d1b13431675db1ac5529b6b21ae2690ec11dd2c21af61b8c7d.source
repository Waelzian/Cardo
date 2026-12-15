using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Services;

/// <summary>恢复路由、调用方绑定、全局插件、插件元数据、原生资源与资源补丁。</summary>
public sealed partial class DeploymentRestoreService
{
    private void WriteRoutes(RestoreWriteContext context)
    {
        foreach (var row in context.Routes)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            context.RouteMap[oldId] = id;
            var appRef = Text(row, "applicationId");
            var clusterRef = Text(row, "upstreamClusterId");
            var protection = RouteProtections.Normalize(Text(row, "protection"));

            db.GatewayRoutes.Add(new GatewayRoute
            {
                Id = id,
                DeploymentId = context.DeploymentId,
                ApplicationId = appRef is not null
                                && context.ApplicationMap.TryGetValue(ParseGuid(appRef), out var appId)
                    ? appId
                    : context.ApplicationMap.Values.First(),
                Kind = Text(row, "kind") ?? RouteKinds.Http,
                Name = Text(row, "name") ?? "route",
                Description = Text(row, "description"),
                Hosts = Strings(row, "hosts"),
                Paths = Raw(row["paths"]) ?? "[]",
                Vars = Raw(row["vars"]) ?? "[]",
                RemoteAddrs = Strings(row, "remoteAddrs"),
                Methods = Strings(row, "methods"),
                MethodScopes = Raw(row["methodScopes"]) ?? "{}",
                Priority = Int(row, "priority") ?? 0,
                EnableWebsocket = Bool(row, "enableWebsocket"),
                Protection = string.IsNullOrWhiteSpace(protection) ? RouteProtections.Bearer : protection,
                UpstreamClusterId = clusterRef is not null
                                    && context.ClusterMap.TryGetValue(ParseGuid(clusterRef), out var clusterId)
                    ? clusterId
                    : null,
                TrafficSplit = Raw(row["trafficSplit"]) ?? "{}",
                ServerAddr = Text(row, "serverAddr"),
                ServerPort = Int(row, "serverPort"),
                RemoteAddr = Text(row, "remoteAddr"),
                Sni = Text(row, "sni"),
                Snis = Strings(row, "snis"),
                TlsPassthrough = Bool(row, "tlsPassthrough"),
                Plugins = Raw(row["plugins"]) ?? "{}",
                Enabled = Bool(row, "enabled", fallback: true),
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                CreatedBy = context.ActorId,
            });
        }

        foreach (var row in context.Bindings)
        {
            if (Text(row, "routeId") is not { } routeRef
                || !context.RouteMap.TryGetValue(ParseGuid(routeRef), out var routeId))
            {
                continue;
            }

            var consumerRef = Text(row, "consumerId");
            var groupRef = Text(row, "consumerGroupId");

            db.GatewayRouteConsumerBindings.Add(new GatewayRouteConsumerBinding
            {
                Id = Guid.CreateVersion7(),
                RouteId = routeId,
                ConsumerId = consumerRef is not null
                             && context.ConsumerMap.TryGetValue(ParseGuid(consumerRef), out var consumerId)
                    ? consumerId
                    : null,
                ConsumerGroupId = groupRef is not null
                                  && context.GroupMap.TryGetValue(ParseGuid(groupRef), out var groupId)
                    ? groupId
                    : null,
                CreatedAt = context.Now,
            });
        }

        var globalPlugins = context.Model["globalPlugins"];

        if (globalPlugins is not null)
        {
            db.GatewayGlobalPlugins.Add(new GatewayGlobalPlugin
            {
                DeploymentId = context.DeploymentId,
                Plugins = Raw(globalPlugins) ?? "{}",
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                UpdatedBy = context.ActorId,
            });
        }
    }

    private void WritePatches(RestoreWriteContext context)
    {
        foreach (var row in context.Metadata)
        {
            db.GatewayPluginMetadata.Add(new GatewayPluginMetadata
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = context.DeploymentId,
                PluginName = Text(row, "pluginName") ?? string.Empty,
                Body = Raw(row["body"]) ?? "{}",
                Hash = Text(row, "hash") ?? string.Empty,
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                CreatedBy = context.ActorId,
                UpdatedBy = context.ActorId,
            });
        }

        foreach (var row in context.NativeResources)
        {
            var id = Guid.CreateVersion7();

            db.GatewayNativeResources.Add(new GatewayNativeResource
            {
                Id = id,
                DeploymentId = context.DeploymentId,
                Kind = Text(row, "kind") ?? string.Empty,
                ResourceId = Text(row, "resourceId") ?? string.Empty,
                Body = Raw(row["body"]) ?? "{}",
                Hash = Text(row, "hash") ?? string.Empty,
                Dependencies = Raw(row["dependencies"]) ?? "[]",
                Enabled = Bool(row, "enabled", fallback: true),
                Source = Text(row, "source") ?? NativeResourceSources.Manual,
                CreatedBy = context.ActorId,
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                Secrets = (row["secrets"] as JsonArray ?? [])
                    .OfType<JsonObject>()
                    .Select(secret => new GatewayNativeResourceSecret
                    {
                        Id = Guid.CreateVersion7(),
                        NativeResourceId = id,
                        FieldPath = Text(secret, "fieldPath") ?? string.Empty,
                        Ciphertext = Text(secret, "ciphertext") ?? string.Empty,
                        UpdatedAt = context.Now,
                    })
                    .ToList(),
            });
        }

        foreach (var row in context.Patches)
        {
            var kind = Text(row, "kind") ?? string.Empty;
            var resourceId = Text(row, "resourceId") ?? string.Empty;
            var mappedId = kind switch
            {
                "route" => context.RouteMap.TryGetValue(ParseGuid(resourceId), out var mapped)
                    ? mapped.ToString()
                    : resourceId,
                "upstream" => context.ClusterMap.TryGetValue(ParseGuid(resourceId), out var mapped)
                    ? mapped.ToString()
                    : resourceId,
                "ssl" => context.CertificateMap.TryGetValue(ParseGuid(resourceId), out var mapped)
                    ? mapped.ToString()
                    : resourceId,
                "global_rule" when resourceId == context.Ids.SourceDeploymentId.ToString()
                    => context.DeploymentId.ToString(),
                _ => resourceId,
            };

            db.GatewayResourcePatches.Add(new GatewayResourcePatch
            {
                DeploymentId = context.DeploymentId,
                Kind = kind,
                ResourceId = mappedId,
                Patch = Raw(row["patch"]) ?? "{}",
                UpdatedAt = context.Now,
                UpdatedBy = context.ActorId,
            });
        }
    }
}
