using System.Globalization;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

public static partial class UpstreamCompiler
{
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
            cluster.Id,
            cluster.EnvironmentId));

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
