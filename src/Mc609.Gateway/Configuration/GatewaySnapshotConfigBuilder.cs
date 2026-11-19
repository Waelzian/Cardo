using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway.Configuration;

/// <summary>把平台快照 DTO 转成 YARP 配置。编译期校验与运行期加载共用同一转换。</summary>
public static class GatewaySnapshotConfigBuilder
{
    public static IReadOnlyList<RouteConfig> BuildRoutes(GatewaySnapshotDocument document)
        => document.Routes.Select(BuildRoute).ToList();

    public static IReadOnlyList<ClusterConfig> BuildClusters(GatewaySnapshotDocument document)
        => document.Clusters.Select(BuildCluster).ToList();

    public static RouteConfig BuildRoute(GatewaySnapshotRoute route)
        => new()
        {
            RouteId = route.RouteId,
            ClusterId = route.ClusterId,
            Order = route.Order,
            Match = new RouteMatch
            {
                Hosts = route.Match.Hosts.Count == 0 ? null : route.Match.Hosts,
                Path = route.Match.Path,
                Methods = route.Match.Methods.Count == 0 ? null : route.Match.Methods,
            },
            Transforms = route.Transforms.Count == 0
                ? null
                : route.Transforms
                    .Select(transform => (IReadOnlyDictionary<string, string>)transform)
                    .ToList(),
            Metadata = new Dictionary<string, string>(route.Metadata, StringComparer.Ordinal),
        };

    public static ClusterConfig BuildCluster(GatewaySnapshotCluster cluster)
        => new()
        {
            ClusterId = cluster.ClusterId,
            LoadBalancingPolicy = cluster.LoadBalancingPolicy,
            Destinations = cluster.Destinations.ToDictionary(
                pair => pair.Key,
                pair => new DestinationConfig
                {
                    Address = pair.Value.Address,
                    Host = pair.Value.Host,
                    Metadata = pair.Value.Metadata.Count == 0
                        ? null
                        : new Dictionary<string, string>(pair.Value.Metadata, StringComparer.Ordinal),
                },
                StringComparer.Ordinal),
            Metadata = cluster.Metadata.Count == 0
                ? null
                : new Dictionary<string, string>(cluster.Metadata, StringComparer.Ordinal),
        };
}
