using System.Text.Json;
using Cardo.Observability.NetworkTraffic;

namespace Cardo.Observability.Observability;

public sealed record GatewayInstanceRef(Guid Id, string Name);

public sealed record GatewayAuthReasonItem(string Reason, long Count);

public sealed record GatewayRouteMetricItem(string Route, string Service, double Qps, double ErrorRate, double P95Ms);

public sealed record GatewayDetailedPoint(
    DateTimeOffset Timestamp,
    double Qps,
    double Status2xx,
    double Status3xx,
    double Status4xx,
    double Status5xx,
    double P50Ms,
    double P95Ms,
    double P99Ms,
    double IngressBps,
    double EgressBps,
    double AuthRequests,
    double AuthDenied);

public sealed record GatewayDetailedMetricsResponse(
    Guid DeploymentId,
    string Window,
    int StepSeconds,
    bool VmAvailable,
    double Qps,
    long TotalRequests,
    long Status2xx,
    long Status3xx,
    long Status4xx,
    long Status5xx,
    double ErrorRate,
    double P50Ms,
    double P95Ms,
    double P99Ms,
    double IngressBps,
    double EgressBps,
    double ActiveConnections,
    IReadOnlyList<GatewayInstanceRef> Instances,
    IReadOnlyList<GatewayDetailedPoint> Points,
    IReadOnlyList<GatewayRouteMetricItem> TopRoutes,
    IReadOnlyList<GatewayAuthReasonItem> AuthReasons);

public sealed partial class GatewayMetricsQueryService
{
    private static GatewayDetailedMetricsResponse FallbackResponse(
        Guid deploymentId,
        string window,
        int stepSeconds,
        List<GatewayInstanceRef> instances,
        Dictionary<DateTimeOffset, (double Req, double Denied)> authByBucket,
        List<GatewayAuthReasonItem> authReasons)
    {
        var points = authByBucket
            .OrderBy(kv => kv.Key)
            .Select(kv => new GatewayDetailedPoint(kv.Key, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, kv.Value.Req, kv.Value.Denied))
            .ToList();
        return new GatewayDetailedMetricsResponse(
            deploymentId, window, stepSeconds, false,
            0, (long)authByBucket.Values.Sum(x => x.Req), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            instances, points, [], authReasons);
    }

    private static string BuildSelector(Guid deploymentId, Guid? instanceId, string? routeRaw)
    {
        var parts = new List<string> { $"gateway_id=\"{deploymentId:D}\"" };
        if (instanceId is { } iid)
        {
            parts.Add($"instance_id=\"{iid:D}\"");
        }

        var route = ObserverMetricsClient.SanitizeLabelValue(routeRaw, 128);
        if (route.Length > 0)
        {
            parts.Add($"route=\"{route}\"");
        }

        return "{" + string.Join(",", parts) + "}";
    }

    private static string RouteKey(IReadOnlyDictionary<string, string> m)
        => m.GetValueOrDefault("route", "default") + "|" + m.GetValueOrDefault("service", string.Empty);

    private static MutableGwPoint GetOrAdd(SortedDictionary<DateTimeOffset, MutableGwPoint> map, DateTimeOffset ts)
    {
        if (!map.TryGetValue(ts, out var pt))
        {
            pt = new MutableGwPoint();
            map[ts] = pt;
        }

        return pt;
    }

    private static void MergeScalar(
        SortedDictionary<DateTimeOffset, MutableGwPoint> map,
        IReadOnlyList<PromMatrixSeries> series,
        Action<MutableGwPoint, double> assign)
    {
        if (series.Count == 0)
        {
            return;
        }

        foreach (var (ts, val) in series[0].Points)
        {
            assign(GetOrAdd(map, ts), Math.Max(0, val));
        }
    }

    private static void MergeReasons(Dictionary<string, long> target, string json)
    {
        try
        {
            var dict = JsonSerializer.Deserialize<Dictionary<string, long>>(json);
            if (dict is null) return;
            foreach (var (k, v) in dict)
            {
                if (v > 0) target[k] = target.GetValueOrDefault(k) + v;
            }
        }
        catch (JsonException) { }
    }

    private static string NormalizeWindow(string? raw) => (raw ?? "1h").Trim().ToLowerInvariant() switch
    {
        "15m" => "15m",
        "6h" => "6h",
        "24h" => "24h",
        "7d" => "7d",
        _ => "1h",
    };

    private static (TimeSpan Span, int StepSeconds, string RateWindow) ResolveSpec(string window) => window switch
    {
        "15m" => (TimeSpan.FromMinutes(15), 15, "1m"),
        "6h" => (TimeSpan.FromHours(6), 120, "2m"),
        "24h" => (TimeSpan.FromHours(24), 300, "5m"),
        "7d" => (TimeSpan.FromDays(7), 1800, "30m"),
        _ => (TimeSpan.FromHours(1), 30, "1m"),
    };

    private sealed class MutableGwPoint
    {
        public double Qps, S2, S3, S4, S5, P50, P95, P99, In, Out, AuthReq, AuthDenied;
    }
}
