using System.Globalization;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

/// <summary>上游编译：负载算法、hash、健康检查、连接池、重试、慢启动与上游 TLS。</summary>
public static class UpstreamCompiler
{
    public static void ValidateForRoute(
        CompileContext context,
        GatewayUpstreamCluster cluster,
        GatewayRoute route)
    {
        var routeId = route.Id.ToString();
        var stream = route.Kind == RouteKinds.Stream;

        if (!UpstreamSchemes.IsValid(cluster.Scheme)
            || (stream
                ? !UpstreamSchemes.IsStreamRouteScheme(cluster.Scheme)
                : !UpstreamSchemes.IsHttpRouteScheme(cluster.Scheme)))
        {
            context.Block(
                "invalid_upstream_scheme",
                stream
                    ? $"路由 {route.Name} 的 L4 上游协议只能是 tcp、udp 或 tls。"
                    : $"路由 {route.Name} 的上游协议与 HTTP 路由不兼容。",
                "route",
                routeId,
                route.Name);
        }

        if (!UpstreamLoadBalancers.IsValid(cluster.LbType))
        {
            context.Block(
                "invalid_lb_type",
                $"上游 {cluster.Name} 的负载算法不合法。",
                "upstream",
                cluster.Id.ToString(),
                cluster.Name);
        }

        if (cluster.LbType == UpstreamLoadBalancers.ConsistentHash)
        {
            if (cluster.HashOn is null || !UpstreamHashOns.IsValid(cluster.HashOn))
            {
                context.Block(
                    "missing_hash_on",
                    $"上游 {cluster.Name} 使用 chash 时必须选择 hash_on。",
                    "upstream",
                    cluster.Id.ToString(),
                    cluster.Name);
            }
            else if (cluster.HashOn == UpstreamHashOns.Consumer)
            {
                if (route.Protection is not (RouteProtections.ApiKey or RouteProtections.Native))
                {
                    context.Block(
                        "consumer_hash_requires_api_key",
                        $"上游 {cluster.Name} 按消费者 hash，但路由 {route.Name} 不是 api_key 或原生认证保护。",
                        "route",
                        routeId,
                        route.Name);
                }
            }
            else if (string.IsNullOrWhiteSpace(cluster.HashKey))
            {
                context.Block(
                    "missing_hash_key",
                    $"上游 {cluster.Name} 使用 chash 时必须填写 hash key。",
                    "upstream",
                    cluster.Id.ToString(),
                    cluster.Name);
            }
        }

        if (cluster.WarmUpEnabled && cluster.LbType != UpstreamLoadBalancers.RoundRobin)
        {
            context.Block(
                "warm_up_requires_roundrobin",
                $"上游 {cluster.Name} 的慢启动只支持 roundrobin。",
                "upstream",
                cluster.Id.ToString(),
                cluster.Name);
        }

        if (cluster.PassiveHealthCheckEnabled && !cluster.HealthCheckEnabled)
        {
            context.Block(
                "passive_requires_active",
                $"上游 {cluster.Name} 的被动健康检查必须与主动检查同时启用。",
                "upstream",
                cluster.Id.ToString(),
                cluster.Name);
        }

        if ((cluster.HealthCheckEnabled || cluster.PassiveHealthCheckEnabled)
            && !HealthCheckTypes.IsAllowedForScheme(cluster.Scheme, cluster.HealthCheckType))
        {
            context.Block(
                "health_check_scheme_mismatch",
                cluster.Scheme == UpstreamSchemes.Udp
                    ? $"上游 {cluster.Name} 的 UDP 协议不支持健康检查。"
                    : $"上游 {cluster.Name} 的 scheme={cluster.Scheme} 不能使用 "
                      + $"{cluster.HealthCheckType} 健康检查。",
                "upstream",
                cluster.Id.ToString(),
                cluster.Name);
        }

        if (cluster.PassHost == UpstreamPassHosts.Rewrite && string.IsNullOrWhiteSpace(cluster.UpstreamHost))
        {
            context.Block(
                "missing_upstream_host",
                $"上游 {cluster.Name} 使用 pass_host=rewrite 但未填写上游 Host。",
                "upstream",
                cluster.Id.ToString(),
                cluster.Name);
        }

        if (cluster.TlsClientCertBindingId is { } bindingId)
        {
            if (!context.CertificateBindings.TryGetValue(bindingId, out var certificateBinding)
                || certificateBinding.DeploymentId != cluster.DeploymentId)
            {
                context.Block(
                    "invalid_client_certificate",
                    $"上游 {cluster.Name} 引用的客户端证书绑定不存在。",
                    "upstream",
                    cluster.Id.ToString(),
                    cluster.Name);
            }
            else if (certificateBinding.Usage != CertificateUsages.Client)
            {
                context.Block(
                    "client_certificate_usage",
                    $"上游 {cluster.Name} 引用的证书绑定 {certificateBinding.Name} 不是 client 用途。",
                    "upstream",
                    cluster.Id.ToString(),
                    cluster.Name);
            }
        }

        if (cluster.Destinations.All(x => !x.Enabled))
        {
            context.Block(
                "cluster_without_destination",
                $"上游 {cluster.Name} 没有启用的目标实例。",
                "upstream",
                cluster.Id.ToString(),
                cluster.Name);
        }

        if (!stream && cluster.Scheme is UpstreamSchemes.Grpc or UpstreamSchemes.Grpcs
            && !route.Methods.Contains("POST", StringComparer.OrdinalIgnoreCase))
        {
            context.Block(
                "grpc_requires_post",
                $"路由 {route.Name} 使用 gRPC 上游时必须声明 POST 方法。",
                "route",
                routeId,
                route.Name);
        }
    }

    public static CompiledResource Build(CompileContext context, GatewayUpstreamCluster cluster)
    {
        var nodes = new JsonObject();

        foreach (var destination in cluster.Destinations
                     .Where(x => x.Enabled)
                     .OrderBy(x => x.Host, StringComparer.Ordinal)
                     .ThenBy(x => x.Port))
        {
            nodes[NodeKey(destination.Host, destination.Port)] = destination.Weight;
        }

        var body = new JsonObject
        {
            ["id"] = cluster.Id.ToString(),
            ["type"] = cluster.LbType,
            ["scheme"] = cluster.Scheme,
            ["nodes"] = nodes,
            ["timeout"] = new JsonObject
            {
                ["connect"] = Number(cluster.ConnectTimeout),
                ["send"] = Number(cluster.SendTimeout),
                ["read"] = Number(cluster.ReadTimeout),
            },
            ["retries"] = cluster.Retries,
            ["pass_host"] = cluster.PassHost,
            ["keepalive_pool"] = new JsonObject
            {
                ["size"] = cluster.KeepalivePoolSize,
                ["idle_timeout"] = Number(cluster.KeepalivePoolIdleTimeout),
                ["requests"] = cluster.KeepalivePoolRequests,
            },
        };

        if (cluster.LbType == UpstreamLoadBalancers.ConsistentHash && cluster.HashOn is not null)
        {
            body["hash_on"] = cluster.HashOn;

            if (!string.IsNullOrWhiteSpace(cluster.HashKey))
            {
                body["key"] = cluster.HashKey;
            }
        }

        if (cluster.RetryTimeout is { } retryTimeout)
        {
            body["retry_timeout"] = Number(retryTimeout);
        }

        if (cluster.PassHost == UpstreamPassHosts.Rewrite && cluster.UpstreamHost is not null)
        {
            body["upstream_host"] = cluster.UpstreamHost;
        }

        if (cluster.HealthCheckEnabled)
        {
            var checks = new JsonObject
            {
                ["active"] = new JsonObject
                {
                    ["type"] = cluster.HealthCheckType,
                    ["timeout"] = cluster.HealthCheckTimeout,
                    ["healthy"] = new JsonObject
                    {
                        ["interval"] = cluster.HealthCheckInterval,
                        ["successes"] = cluster.HealthCheckHealthy,
                    },
                    ["unhealthy"] = new JsonObject
                    {
                        ["interval"] = cluster.HealthCheckInterval,
                        ["http_failures"] = cluster.HealthCheckUnhealthy,
                        ["tcp_failures"] = cluster.HealthCheckUnhealthy,
                    },
                },
            };

            if (cluster.HealthCheckType is HealthCheckTypes.Http or HealthCheckTypes.Https)
            {
                ((JsonObject)checks["active"]!)["http_path"] = cluster.HealthCheckPath;
            }

            if (cluster.PassiveHealthCheckEnabled)
            {
                var passive = new JsonObject
                {
                    ["type"] = cluster.HealthCheckType,
                    ["healthy"] = new JsonObject
                    {
                        ["successes"] = cluster.PassiveHealthySuccesses,
                    },
                    ["unhealthy"] = new JsonObject
                    {
                        ["http_failures"] = cluster.PassiveUnhealthyHttpFailures,
                        ["tcp_failures"] = cluster.PassiveUnhealthyTcpFailures,
                        ["timeouts"] = cluster.PassiveUnhealthyTimeouts,
                    },
                };

                if (cluster.HealthCheckType is HealthCheckTypes.Http or HealthCheckTypes.Https)
                {
                    if (cluster.PassiveHealthyHttpStatuses.Count > 0)
                    {
                        ((JsonObject)passive["healthy"]!)["http_statuses"] =
                            CompileJson.Ints(cluster.PassiveHealthyHttpStatuses);
                    }

                    if (cluster.PassiveUnhealthyHttpStatuses.Count > 0)
                    {
                        ((JsonObject)passive["unhealthy"]!)["http_statuses"] =
                            CompileJson.Ints(cluster.PassiveUnhealthyHttpStatuses);
                    }
                }

                checks["passive"] = passive;
            }

            body["checks"] = checks;
        }

        if (cluster.WarmUpEnabled)
        {
            body["warm_up_conf"] = new JsonObject
            {
                ["slow_start_time_seconds"] = cluster.WarmUpSeconds,
                ["min_weight_percent"] = cluster.WarmUpMinWeightPercent,
            };
        }

        if (cluster.TlsVerify is not null
            || cluster.TlsClientCertBindingId is not null
            || !string.IsNullOrWhiteSpace(cluster.TlsCaCerts))
        {
            var tls = new JsonObject();

            if (cluster.TlsVerify is { } verify)
            {
                tls["verify"] = verify;
            }

            if (cluster.TlsClientCertBindingId is { } bindingId)
            {
                tls["client_cert_id"] = bindingId.ToString();
            }

            if (!string.IsNullOrWhiteSpace(cluster.TlsCaCerts))
            {
                tls["ca_certs"] = new JsonArray(cluster.TlsCaCerts);
            }

            body["tls"] = tls;
        }

        body["labels"] = CompileJson.Labels(GatewayLabels.For(
            SnapshotResourceKinds.Upstream,
            cluster.DeploymentId,
            cluster.Id));

        return context.Add(
            SnapshotResourceKinds.Upstream,
            cluster.Id.ToString(),
            body,
            [],
            []);
    }

    private static string NodeKey(string host, int port)
        => host.Contains(':') && !host.StartsWith('[') ? $"[{host}]:{port}" : $"{host}:{port}";

    private static decimal Number(decimal value) => decimal.Parse(
        value.ToString("0.###", CultureInfo.InvariantCulture),
        CultureInfo.InvariantCulture);
}
