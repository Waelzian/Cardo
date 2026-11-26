using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 管理状态全量副本。变更集用它与最近一次 converged 发布的 baseline 比较；
/// 不含时间戳与显示名之外的非编辑字段，保证草稿未变时 diff 为空。
/// 密钥与插件密文字段永不进入 baseline。
/// </summary>
public static class GatewayBaseline
{
    public static string Build(GatewayCompileInput input)
    {
        var root = new JsonObject
        {
            ["applications"] = Array(input.Applications
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["resourceIdentifier"] = x.ResourceIdentifier,
                    ["enabled"] = x.Enabled,
                })),
            ["routes"] = Array(input.Routes
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["applicationId"] = x.ApplicationId.ToString(),
                    ["kind"] = x.Kind,
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["hosts"] = Strings(x.Hosts),
                    ["paths"] = JsonNode.Parse(x.Paths),
                    ["vars"] = JsonNode.Parse(x.Vars),
                    ["remoteAddrs"] = Strings(x.RemoteAddrs),
                    ["methods"] = Strings(x.Methods),
                    ["methodScopes"] = JsonNode.Parse(x.MethodScopes),
                    ["priority"] = x.Priority,
                    ["enableWebsocket"] = x.EnableWebsocket,
                    ["protection"] = x.Protection,
                    ["upstreamClusterId"] = x.UpstreamClusterId?.ToString(),
                    ["trafficSplit"] = JsonNode.Parse(x.TrafficSplit),
                    ["serverAddr"] = x.ServerAddr,
                    ["serverPort"] = x.ServerPort,
                    ["remoteAddr"] = x.RemoteAddr,
                    ["sni"] = x.Sni,
                    ["snis"] = Strings(x.Snis),
                    ["tlsPassthrough"] = x.TlsPassthrough,
                    ["plugins"] = JsonNode.Parse(x.Plugins),
                    ["enabled"] = x.Enabled,
                })),
            ["bindings"] = Array(input.Bindings
                .OrderBy(x => x.RouteId)
                .ThenBy(x => x.ConsumerId ?? x.ConsumerGroupId)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["routeId"] = x.RouteId.ToString(),
                    ["consumerId"] = x.ConsumerId?.ToString(),
                    ["consumerGroupId"] = x.ConsumerGroupId?.ToString(),
                })),
            ["clusters"] = Array(input.Clusters
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["scheme"] = x.Scheme,
                    ["lbType"] = x.LbType,
                    ["hashOn"] = x.HashOn,
                    ["hashKey"] = x.HashKey,
                    ["passHost"] = x.PassHost,
                    ["upstreamHost"] = x.UpstreamHost,
                    ["connectTimeout"] = x.ConnectTimeout,
                    ["sendTimeout"] = x.SendTimeout,
                    ["readTimeout"] = x.ReadTimeout,
                    ["retries"] = x.Retries,
                    ["retryTimeout"] = x.RetryTimeout,
                    ["healthCheckEnabled"] = x.HealthCheckEnabled,
                    ["healthCheckType"] = x.HealthCheckType,
                    ["healthCheckPath"] = x.HealthCheckPath,
                    ["healthCheckInterval"] = x.HealthCheckInterval,
                    ["healthCheckTimeout"] = x.HealthCheckTimeout,
                    ["healthCheckHealthy"] = x.HealthCheckHealthy,
                    ["healthCheckUnhealthy"] = x.HealthCheckUnhealthy,
                    ["passiveHealthCheckEnabled"] = x.PassiveHealthCheckEnabled,
                    ["passiveHealthyHttpStatuses"] = Ints(x.PassiveHealthyHttpStatuses),
                    ["passiveUnhealthyHttpStatuses"] = Ints(x.PassiveUnhealthyHttpStatuses),
                    ["passiveHealthySuccesses"] = x.PassiveHealthySuccesses,
                    ["passiveUnhealthyHttpFailures"] = x.PassiveUnhealthyHttpFailures,
                    ["passiveUnhealthyTcpFailures"] = x.PassiveUnhealthyTcpFailures,
                    ["passiveUnhealthyTimeouts"] = x.PassiveUnhealthyTimeouts,
                    ["keepalivePoolSize"] = x.KeepalivePoolSize,
                    ["keepalivePoolIdleTimeout"] = x.KeepalivePoolIdleTimeout,
                    ["keepalivePoolRequests"] = x.KeepalivePoolRequests,
                    ["warmUpEnabled"] = x.WarmUpEnabled,
                    ["warmUpSeconds"] = x.WarmUpSeconds,
                    ["warmUpMinWeightPercent"] = x.WarmUpMinWeightPercent,
                    ["tlsVerify"] = x.TlsVerify,
                    ["tlsClientCertId"] = x.TlsClientCertId?.ToString(),
                    ["tlsCaCerts"] = x.TlsCaCerts,
                })),
            ["destinations"] = Array(input.Clusters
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
            ["certificates"] = Array(input.Certificates
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["usage"] = x.Usage,
                    ["source"] = x.Source,
                    ["systemManaged"] = x.SystemManaged,
                    ["snis"] = Strings(x.Snis),
                    ["sslProtocols"] = Strings(x.SslProtocols),
                    ["clientDepth"] = x.ClientDepth,
                    ["hasClientCa"] = !string.IsNullOrWhiteSpace(x.ClientCa),
                    ["acmeIssuerId"] = x.AcmeIssuerId?.ToString(),
                    ["acmeDomains"] = Strings(x.AcmeDomains),
                    ["autoRenew"] = x.AutoRenew,
                    ["status"] = x.Status,
                    ["expiresAt"] = x.ExpiresAt?.ToUnixTimeSeconds(),
                    ["pairCount"] = PairCount(x.Pairs),
                })),
            ["consumers"] = Array(input.Consumers
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["username"] = x.Username,
                    ["displayName"] = x.DisplayName,
                    ["enabled"] = x.Enabled,
                    ["consumerGroupId"] = x.ConsumerGroupId?.ToString(),
                })),
            ["consumerGroups"] = Array(input.ConsumerGroups
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["plugins"] = JsonNode.Parse(x.Plugins),
                    ["enabled"] = x.Enabled,
                })),
            ["credentials"] = Array(input.Credentials
                .OrderBy(x => x.Id)
                .Select(x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["consumerId"] = x.ConsumerId.ToString(),
                    ["name"] = x.Name,
                    ["keyPrefix"] = x.KeyPrefix,
                    ["expiresAt"] = x.ExpiresAt?.ToUnixTimeSeconds(),
                    ["revokedAt"] = x.RevokedAt?.ToUnixTimeSeconds(),
                })),
            ["globalPlugins"] = input.GlobalPlugins is null
                ? new JsonArray()
                : new JsonArray(new JsonObject
                {
                    ["id"] = input.GlobalPlugins.DeploymentId.ToString(),
                    ["name"] = "global",
                    ["plugins"] = JsonNode.Parse(input.GlobalPlugins.Plugins),
                }),
            ["pluginMetadata"] = Array(input.PluginMetadata
                .OrderBy(x => x.PluginName)
                .Select(x => new JsonObject
                {
                    ["plugin"] = x.PluginName,
                    ["body"] = JsonNode.Parse(x.Body),
                })),
        };

        return ResourceNormalizer.Serialize(root);
    }

    private static int PairCount(string pairs)
    {
        try
        {
            return JsonNode.Parse(pairs) is JsonArray array ? array.Count : 0;
        }
        catch (System.Text.Json.JsonException)
        {
            return 0;
        }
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

    private static JsonArray Strings(IEnumerable<string> values) => Array(values.Select(x => (JsonNode?)x));

    private static JsonArray Ints(IEnumerable<int> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
        {
            array.Add(value);
        }

        return array;
    }
}
