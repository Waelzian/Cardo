using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway.Configuration;

/// <summary>把平台快照 DTO 转成 YARP 配置。编译期校验与运行期加载共用同一转换。</summary>
public static class GatewaySnapshotConfigBuilder
{
    private const string ReservedPrefix = "mc609:";
    private const string PolicyMetadataKey = "mc609.policy";

    public static IReadOnlyList<RouteConfig> BuildRoutes(
        GatewaySnapshotDocument document,
        List<string>? reservedKeyDrops = null)
        => document.Routes.Select(route => BuildRoute(route, reservedKeyDrops)).ToList();

    public static IReadOnlyList<ClusterConfig> BuildClusters(
        GatewaySnapshotDocument document,
        List<string>? reservedKeyDrops = null)
        => document.Clusters.Select(cluster => BuildCluster(cluster, reservedKeyDrops)).ToList();

    public static RouteConfig BuildRoute(GatewaySnapshotRoute route, List<string>? reservedKeyDrops = null)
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
            Metadata = SanitizeMetadata(route.Metadata, route.RouteId, reservedKeyDrops),
        };

    public static ClusterConfig BuildCluster(GatewaySnapshotCluster cluster, List<string>? reservedKeyDrops = null)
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
                        : SanitizeMetadata(pair.Value.Metadata, $"{cluster.ClusterId}/{pair.Key}", reservedKeyDrops),
                },
                StringComparer.Ordinal),
            Metadata = cluster.Metadata.Count == 0
                ? null
                : SanitizeMetadata(cluster.Metadata, cluster.ClusterId, reservedKeyDrops),
        };

    /// <summary>
    /// 用户 metadata 只保留非保留键与指纹键；其余 <c>mc609:</c> 前缀键在加载时
    /// 剥离（管理面写入路径已拒绝，这里防数据库直写与旧 schema 载荷）。
    /// </summary>
    private static Dictionary<string, string> SanitizeMetadata(
        IReadOnlyDictionary<string, string> metadata,
        string owner,
        List<string>? drops)
    {
        var cleaned = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in metadata)
        {
            if (key.StartsWith(ReservedPrefix, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(key, PolicyMetadataKey, StringComparison.Ordinal))
            {
                drops?.Add($"{owner}: {key}");
                continue;
            }

            cleaned[key] = value;
        }

        return cleaned;
    }
}
