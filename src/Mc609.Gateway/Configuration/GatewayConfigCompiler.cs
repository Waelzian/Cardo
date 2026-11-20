using Mc609.Data.Entities;
using Mc609.Gateway.Runtime;
using Mc609.Gateway.Services;
using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway.Configuration;

public sealed record GatewayCompileInput(
    IReadOnlyList<GatewayApplication> Applications,
    IReadOnlyList<GatewayRoute> Routes,
    IReadOnlyList<GatewayCluster> Clusters,
    IReadOnlyList<GatewayDestination> Destinations);

public sealed record GatewayCompileResult(
    GatewaySnapshotDocument Document,
    string Hash,
    IReadOnlyList<RouteConfig> Routes,
    IReadOnlyList<ClusterConfig> Clusters);

/// <summary>
/// 把管理模型编译成不可变快照载荷，并调用 YARP 校验。
/// 编译只包含启用的应用、路由、集群与目标实例；未被引用的集群不进入快照。
/// </summary>
public sealed class GatewayConfigCompiler(
    GatewayConfigValidator validator,
    ILogger<GatewayConfigCompiler> logger)
{
    public async Task<GatewayCompileResult> CompileAsync(
        GatewayCompileInput input,
        CancellationToken cancellationToken)
    {
        var applications = input.Applications
            .Where(x => x.Enabled)
            .ToDictionary(x => x.Id);

        var clusters = input.Clusters
            .Where(x => x.Enabled)
            .ToDictionary(x => x.Id);

        var destinationsByCluster = input.Destinations
            .Where(x => x.Enabled)
            .GroupBy(x => x.ClusterId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(x => x.Id).ToList());

        var document = new GatewaySnapshotDocument();
        var usedClusters = new HashSet<Guid>();

        foreach (var route in input.Routes.Where(x => x.Enabled).OrderBy(x => x.Id))
        {
            if (!applications.ContainsKey(route.ApplicationId)
                || !clusters.TryGetValue(route.ClusterId, out var cluster)
                || !destinationsByCluster.TryGetValue(cluster.Id, out var destinations)
                || destinations.Count == 0)
            {
                continue;
            }

            usedClusters.Add(cluster.Id);
            document.Routes.Add(BuildRoute(route, document.Policies));
        }

        foreach (var cluster in clusters.Values.Where(x => usedClusters.Contains(x.Id)).OrderBy(x => x.Id))
        {
            document.Clusters.Add(BuildCluster(cluster, destinationsByCluster[cluster.Id]));
        }

        var routeConfigs = GatewaySnapshotConfigBuilder.BuildRoutes(document);
        var clusterConfigs = GatewaySnapshotConfigBuilder.BuildClusters(document);

        await validator.ValidateAsync(routeConfigs, clusterConfigs);

        var hash = GatewaySnapshotJson.ComputeHash(document);
        logger.LogDebug(
            "网关配置编译完成：{RouteCount} 条路由、{ClusterCount} 个集群、{PolicyCount} 个策略，hash={Hash}。",
            document.Routes.Count,
            document.Clusters.Count,
            document.Policies.Count,
            hash[..12]);

        return new GatewayCompileResult(document, hash, routeConfigs, clusterConfigs);
    }

    private static GatewaySnapshotRoute BuildRoute(
        GatewayRoute route,
        SortedDictionary<string, GatewaySnapshotPolicy> policies)
    {
        var metadata = GatewayYarpExtensionParser.ParseMetadataOnly(route.YarpJson, $"路由 {route.Name}");

        var scopes = route.RequiredScopes
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        var fingerprint = GatewayRoutePolicy.ComputeFingerprint(
            route.Protection,
            route.ResourceIdentifier,
            scopes,
            route.StripAuthorization);

        metadata[GatewayPolicyEndpointConvention.PolicyMetadataKey] = fingerprint;
        policies[fingerprint] = new GatewaySnapshotPolicy(
            route.Protection,
            route.ResourceIdentifier,
            scopes,
            route.StripAuthorization);

        var snapshot = new GatewaySnapshotRoute
        {
            RouteId = $"route:{route.Id}",
            ClusterId = $"cluster:{route.ClusterId}",
            Order = route.Order,
            Match = new GatewaySnapshotMatch
            {
                Hosts = route.Hosts
                    .Select(x => x.Trim().ToLowerInvariant())
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .ToList(),
                Path = ResolvePath(route),
                Methods = route.Methods
                    .Select(x => x.Trim().ToUpperInvariant())
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .ToList(),
            },
            Metadata = metadata,
        };

        snapshot.Transforms.Add(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["X-Forwarded"] = "Set",
        });

        // X-Forwarded-Port 由 GatewayProtectionMiddleware 直接覆盖（YARP 的
        // RequestHeader 变换只接受静态值，取不到动态端口）。

        if (!string.IsNullOrWhiteSpace(route.PathPrefix))
        {
            snapshot.Transforms.Add(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["RequestHeader"] = "X-Forwarded-Prefix",
                ["Set"] = route.PathPrefix,
            });

            if (route.StripPrefix)
            {
                snapshot.Transforms.Add(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["PathRemovePrefix"] = route.PathPrefix,
                });
            }
        }

        return snapshot;
    }

    private static GatewaySnapshotCluster BuildCluster(
        GatewayCluster cluster,
        IReadOnlyList<GatewayDestination> destinations)
    {
        var snapshot = new GatewaySnapshotCluster
        {
            ClusterId = $"cluster:{cluster.Id}",
            LoadBalancingPolicy = "RoundRobin",
            Metadata = GatewayYarpExtensionParser.ParseMetadataOnly(
                cluster.YarpJson,
                $"集群 {cluster.Name}"),
        };

        foreach (var destination in destinations)
        {
            snapshot.Destinations[$"dest:{destination.Id}"] = new GatewaySnapshotDestination
            {
                Address = destination.Address,
                Host = string.IsNullOrWhiteSpace(destination.Host) ? null : destination.Host,
                Metadata = GatewayYarpExtensionParser.ParseDestinationMetadata(
                    destination.MetadataJson,
                    $"目标实例 {destination.Name}"),
            };
        }

        return snapshot;
    }

    /// <summary>path_pattern 为空时由 path_prefix 生成；两者都为空但有 Hosts 时兜底 catch-all。</summary>
    private static string? ResolvePath(GatewayRoute route)
    {
        if (!string.IsNullOrWhiteSpace(route.PathPattern))
        {
            return route.PathPattern;
        }

        if (!string.IsNullOrWhiteSpace(route.PathPrefix))
        {
            return route.PathPrefix + "/{**catch-all}";
        }

        return route.Hosts.Length > 0 ? "/{**catch-all}" : null;
    }
}
