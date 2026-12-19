using System.Globalization;
using System.Threading.Channels;

namespace Cardo.Observability.GatewayMetrics;

public sealed record GatewayLiveRoutePoint(string Route, double Qps, double ErrorRate);

public sealed record GatewayLiveFrame(
    DateTimeOffset Timestamp,
    double Qps,
    double Status2xx,
    double Status3xx,
    double Status4xx,
    double Status5xx,
    double P95Ms,
    double IngressBps,
    double EgressBps,
    double ActiveConnections,
    double AuthDenied,
    IReadOnlyList<GatewayLiveRoutePoint> TopRoutes,
    bool Degraded);

public sealed partial class GatewayLiveWatchHub
{
    private static void AccumulateStatus(
        GatewayScrapeSnapshot prev,
        GatewayScrapeSnapshot cur,
        double sec,
        ref double qps,
        ref double s2,
        ref double s3,
        ref double s4,
        ref double s5,
        Dictionary<string, (double Req, double Err)> routeTotals)
    {
        var prevMap = prev.HttpStatus.ToDictionary(
            x => $"{x.Code}|{x.Route}|{x.Service}", x => x.Value, StringComparer.Ordinal);
        foreach (var item in cur.HttpStatus)
        {
            var key = $"{item.Code}|{item.Route}|{item.Service}";
            var rate = Delta(item.Value, prevMap.GetValueOrDefault(key)) / sec;
            if (rate <= 0)
            {
                continue;
            }

            qps += rate;
            var err = 0d;
            if (item.Code.StartsWith('2')) s2 += rate;
            else if (item.Code.StartsWith('3')) s3 += rate;
            else if (item.Code.StartsWith('4')) { s4 += rate; err = rate; }
            else if (item.Code.StartsWith('5')) { s5 += rate; err = rate; }

            var existing = routeTotals.GetValueOrDefault(item.Route);
            routeTotals[item.Route] = (existing.Req + rate, existing.Err + err);
        }
    }

    private static void AccumulateBandwidth(
        GatewayScrapeSnapshot prev,
        GatewayScrapeSnapshot cur,
        double sec,
        ref double ingress,
        ref double egress)
    {
        var prevMap = prev.Bandwidth.ToDictionary(
            x => $"{x.Type}|{x.Route}|{x.Service}", x => x.Value, StringComparer.Ordinal);
        foreach (var item in cur.Bandwidth)
        {
            var key = $"{item.Type}|{item.Route}|{item.Service}";
            var rate = Delta(item.Value, prevMap.GetValueOrDefault(key)) / sec;
            if (string.Equals(item.Type, "ingress", StringComparison.OrdinalIgnoreCase)) ingress += rate;
            else egress += rate;
        }
    }

    private static void AccumulateLatency(
        GatewayScrapeSnapshot prev,
        GatewayScrapeSnapshot cur,
        SortedDictionary<double, double> bucketDeltas,
        ref double infDelta)
    {
        var prevMap = prev.LatencyBuckets.ToDictionary(
            x => $"{x.Le}|{x.Route}|{x.Service}", x => x.Value, StringComparer.Ordinal);
        foreach (var item in cur.LatencyBuckets)
        {
            var key = $"{item.Le}|{item.Route}|{item.Service}";
            var d = Delta(item.Value, prevMap.GetValueOrDefault(key));
            if (item.Le is "+Inf" or "Inf")
            {
                infDelta += d;
                continue;
            }

            if (double.TryParse(item.Le, NumberStyles.Float, CultureInfo.InvariantCulture, out var bound))
            {
                bucketDeltas[bound] = bucketDeltas.GetValueOrDefault(bound) + d;
            }
        }
    }

    private static double EstimateQuantile(SortedDictionary<double, double> buckets, double infTotal, double q)
    {
        var total = infTotal;
        if (total <= 0)
        {
            return 0;
        }

        var target = total * q;
        foreach (var (bound, cumulative) in buckets)
        {
            if (cumulative >= target)
            {
                return bound;
            }
        }

        return buckets.Count > 0 ? buckets.Keys.Last() : 0;
    }

    private static double Delta(double cur, double prev) => cur >= prev ? cur - prev : cur;
}

public sealed class GatewayLiveSubscription(
    GatewayLiveWatchHub owner,
    Guid deploymentId,
    Channel<GatewayLiveFrame> channel) : IDisposable
{
    public ChannelReader<GatewayLiveFrame> Reader => channel.Reader;

    public void Dispose() => owner.Unsubscribe(deploymentId, channel);
}
