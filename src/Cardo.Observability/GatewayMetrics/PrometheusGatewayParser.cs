namespace Cardo.Observability.GatewayMetrics;

public static partial class PrometheusGatewayParser
{
    private const int MaxRouteServicePairs = 200;

    /// <summary>
    /// 解析 APISIX Prometheus 文本。返回 false 表示响应不像指标数据（空响应、HTML 错误页等），
    /// 调用方必须保留上一次基线，不能把全 0 当成真实计数器重置。
    /// </summary>
    public static bool TryParse(string body, out GatewayCounters counters)
    {
        if (!TryParseSnapshot(body, out var snapshot))
        {
            counters = snapshot.Counters;
            return false;
        }

        counters = snapshot.Counters;
        return snapshot.HasAuthMetrics;
    }

    public static bool TryParseSnapshot(string body, out GatewayScrapeSnapshot snapshot)
    {
        double requests = 0;
        double allowed = 0;
        double denied = 0;
        double refreshOk = 0;
        double refreshFail = 0;
        double refreshLocked = 0;
        double breakerOpen = 0;
        double mappingWriteFailed = 0;
        var reasons = new Dictionary<string, double>(StringComparer.Ordinal);
        var sawCardoMetric = false;
        var sawApisixMetric = false;

        var httpStatus = new List<GatewayHttpStatusSample>();
        var latencyBuckets = new List<GatewayLatencyBucketSample>();
        var bandwidth = new List<GatewayBandwidthSample>();
        var connections = new List<GatewayConnectionSample>();
        var authRequests = new List<GatewayAuthRequestSample>();
        var routePairs = new HashSet<string>(StringComparer.Ordinal);

        bool TrackRoute(string route, string service)
        {
            var key = route + "\0" + service;
            if (routePairs.Contains(key))
            {
                return true;
            }

            if (routePairs.Count >= MaxRouteServicePairs)
            {
                return false;
            }

            routePairs.Add(key);
            return true;
        }

        foreach (var rawLine in body.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            if (!TryParseSample(line, out var name, out var labels, out var value))
            {
                continue;
            }

            if (name.StartsWith("apisix_", StringComparison.Ordinal))
            {
                sawApisixMetric = true;
            }

            if (name.StartsWith("apisix_cardo_auth_", StringComparison.Ordinal))
            {
                sawCardoMetric = true;
            }

            switch (name)
            {
                case "apisix_cardo_auth_requests_total":
                    requests += value;
                    var authResult = labels.GetValueOrDefault("result") ?? string.Empty;
                    if (authResult == "allow")
                    {
                        allowed += value;
                    }
                    else if (authResult == "deny")
                    {
                        denied += value;
                    }

                    var reason = labels.GetValueOrDefault("reason") ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(reason))
                    {
                        reasons[reason] = reasons.GetValueOrDefault(reason) + value;
                    }

                    authRequests.Add(new GatewayAuthRequestSample(authResult, reason, value));
                    break;

                case "apisix_cardo_auth_refresh_total":
                    var refreshResult = labels.GetValueOrDefault("result");
                    if (refreshResult == "ok")
                    {
                        refreshOk += value;
                    }
                    else if (refreshResult == "locked")
                    {
                        refreshLocked += value;
                    }
                    else
                    {
                        refreshFail += value;
                    }

                    break;

                case "apisix_cardo_auth_breaker_open_total":
                    breakerOpen += value;
                    break;

                case "apisix_cardo_auth_mapping_write_failed_total":
                    mappingWriteFailed += value;
                    break;

                case "apisix_http_status":
                {
                    var route = labels.GetValueOrDefault("route") ?? string.Empty;
                    var service = labels.GetValueOrDefault("service") ?? string.Empty;
                    if (TrackRoute(route, service))
                    {
                        var code = labels.GetValueOrDefault("code") ?? "0";
                        httpStatus.Add(new GatewayHttpStatusSample(code, route, service, value));
                    }

                    break;
                }

                case "apisix_http_latency_bucket":
                {
                    var route = labels.GetValueOrDefault("route") ?? string.Empty;
                    var service = labels.GetValueOrDefault("service") ?? string.Empty;
                    var le = labels.GetValueOrDefault("le") ?? "+Inf";
                    var type = labels.GetValueOrDefault("type") ?? "request";
                    if (type == "request" && TrackRoute(route, service))
                    {
                        latencyBuckets.Add(new GatewayLatencyBucketSample(le, route, service, value));
                    }

                    break;
                }

                case "apisix_bandwidth":
                {
                    var route = labels.GetValueOrDefault("route") ?? string.Empty;
                    var service = labels.GetValueOrDefault("service") ?? string.Empty;
                    var type = labels.GetValueOrDefault("type") ?? "egress";
                    if (TrackRoute(route, service))
                    {
                        bandwidth.Add(new GatewayBandwidthSample(type, route, service, value));
                    }

                    break;
                }

                case "apisix_nginx_http_current_connections":
                {
                    var state = labels.GetValueOrDefault("state") ?? "active";
                    connections.Add(new GatewayConnectionSample(state, value));
                    break;
                }
            }
        }

        var counters = new GatewayCounters(
            requests,
            allowed,
            denied,
            reasons,
            refreshOk,
            refreshFail,
            refreshLocked,
            breakerOpen,
            mappingWriteFailed);

        snapshot = new GatewayScrapeSnapshot(
            counters,
            sawCardoMetric,
            httpStatus,
            latencyBuckets,
            bandwidth,
            connections,
            authRequests);

        return sawApisixMetric || sawCardoMetric;
    }
}
