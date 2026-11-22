using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 管理状态全量副本。变更集用它与最近一次 converged 发布的 baseline 比较；
/// 不含时间戳与显示名之外的非编辑字段，保证草稿未变时 diff 为空。
/// </summary>
public static class GatewayBaseline
{
    public static string Build(
        IReadOnlyList<GatewayApplication> applications,
        IReadOnlyList<GatewayRoute> routes,
        IReadOnlyList<GatewayUpstreamCluster> clusters)
    {
        var root = new JsonObject
        {
            ["applications"] = Array(applications
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["resourceIdentifier"] = x.ResourceIdentifier,
                    ["enabled"] = x.Enabled,
                })),
            ["routes"] = Array(routes
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["applicationId"] = x.ApplicationId.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["hosts"] = Strings(x.Hosts),
                    ["path"] = x.Path,
                    ["pathType"] = x.PathType,
                    ["methods"] = Strings(x.Methods),
                    ["priority"] = x.Priority,
                    ["protection"] = x.Protection,
                    ["requiredScopes"] = Strings(x.RequiredScopes),
                    ["upstreamClusterId"] = x.UpstreamClusterId.ToString(),
                    ["plugins"] = JsonNode.Parse(x.Plugins),
                    ["enabled"] = x.Enabled,
                })),
            ["clusters"] = Array(clusters
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["scheme"] = x.Scheme,
                    ["lbType"] = x.LbType,
                    ["passHost"] = x.PassHost,
                    ["upstreamHost"] = x.UpstreamHost,
                    ["connectTimeout"] = x.ConnectTimeout,
                    ["sendTimeout"] = x.SendTimeout,
                    ["readTimeout"] = x.ReadTimeout,
                    ["retries"] = x.Retries,
                    ["healthCheckEnabled"] = x.HealthCheckEnabled,
                    ["healthCheckPath"] = x.HealthCheckPath,
                    ["healthCheckInterval"] = x.HealthCheckInterval,
                    ["healthCheckTimeout"] = x.HealthCheckTimeout,
                    ["healthCheckHealthy"] = x.HealthCheckHealthy,
                    ["healthCheckUnhealthy"] = x.HealthCheckUnhealthy,
                })),
            ["destinations"] = Array(clusters
                .OrderBy(x => x.Id)
                .SelectMany(cluster => cluster.Destinations.OrderBy(x => x.Id))
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["clusterId"] = x.ClusterId.ToString(),
                    ["host"] = x.Host,
                    ["port"] = x.Port,
                    ["weight"] = x.Weight,
                    ["enabled"] = x.Enabled,
                })),
        };

        return ResourceNormalizer.Serialize(root);
    }

    private static JsonArray Array(IEnumerable<JsonNode?> items)
    {
        var array = new JsonArray();
        foreach (var item in items)
        {
            array.Add(item);
        }

        return array;
    }

    private static JsonArray Strings(IEnumerable<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
        {
            array.Add(value);
        }

        return array;
    }
}
