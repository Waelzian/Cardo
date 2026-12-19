using Cardo.Data;
using Cardo.Observability.NetworkTraffic;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Observability.Observability;

/// <summary>精细化网关指标查询：联合 VictoriaMetrics（HTTP 状态码/延迟分位/带宽/路由）与 PG auth rollup reason 计数。</summary>
public sealed partial class GatewayMetricsQueryService(
    CardoDbContext db,
    IEnvironmentContext envContext,
    ObserverMetricsClient promClient,
    IClock clock)
{
    public async Task<GatewayDetailedMetricsResponse> GetDetailedMetricsAsync(
        Guid deploymentId,
        string? windowRaw,
        Guid? instanceId,
        string? routeRaw,
        CancellationToken cancellationToken)
    {
        if (envContext.IsResolved
            && !envContext.IsPlatformAdmin
            && !await db.GatewayEnvironmentGrants.AnyAsync(
                g => g.DeploymentId == deploymentId && g.EnvironmentId == envContext.EnvironmentId,
                cancellationToken))
        {
            throw BusinessErrorException.NotFound("网关部署");
        }

        var window = NormalizeWindow(windowRaw);
        var (span, stepSeconds, rateWindow) = ResolveSpec(window);
        var to = clock.UtcNow;
        var from = to.Subtract(span);

        var instances = await db.GatewayInstances
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId && x.DeletedAt == null)
            .OrderBy(x => x.Name)
            .Select(x => new GatewayInstanceRef(x.Id, x.Name))
            .ToListAsync(cancellationToken);

        var rollups = await db.GatewayMetricRollups
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId
                        && x.ScrapeOk
                        && (instanceId == null || x.InstanceId == instanceId)
                        && x.BucketAt >= from
                        && x.BucketAt <= to)
            .ToListAsync(cancellationToken);

        var authByBucket = rollups
            .GroupBy(x => x.BucketAt)
            .OrderBy(g => g.Key)
            .ToDictionary(
                g => g.Key,
                g => (Req: (double)g.Sum(r => r.Requests), Denied: (double)g.Sum(r => r.Denied)));

        var reasonTotals = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var r in rollups)
        {
            MergeReasons(reasonTotals, r.ReasonCounts);
        }

        var authReasons = reasonTotals
            .OrderByDescending(kv => kv.Value)
            .Take(20)
            .Select(kv => new GatewayAuthReasonItem(kv.Key, kv.Value))
            .ToList();

        if (!promClient.Enabled)
        {
            return FallbackResponse(deploymentId, window, stepSeconds, instances, authByBucket, authReasons);
        }

        var selector = BuildSelector(deploymentId, instanceId, routeRaw);
        var connSelector = BuildSelector(deploymentId, instanceId, null);

        try
        {
            var statusTask = promClient.QueryRangeAsync(
                $"sum by (code) (rate(cardo_gw_http_requests_total{selector}[{rateWindow}]))",
                from, to, stepSeconds, cancellationToken);
            var p50Task = promClient.QueryRangeAsync(
                $"histogram_quantile(0.50, sum by (le) (rate(cardo_gw_http_latency_bucket{selector}[{rateWindow}])))",
                from, to, stepSeconds, cancellationToken);
            var p95Task = promClient.QueryRangeAsync(
                $"histogram_quantile(0.95, sum by (le) (rate(cardo_gw_http_latency_bucket{selector}[{rateWindow}])))",
                from, to, stepSeconds, cancellationToken);
            var p99Task = promClient.QueryRangeAsync(
                $"histogram_quantile(0.99, sum by (le) (rate(cardo_gw_http_latency_bucket{selector}[{rateWindow}])))",
                from, to, stepSeconds, cancellationToken);
            var bwTask = promClient.QueryRangeAsync(
                $"sum by (type) (rate(cardo_gw_bandwidth_bytes_total{selector}[{rateWindow}]))",
                from, to, stepSeconds, cancellationToken);
            var totalIncTask = promClient.QueryInstantAsync(
                $"sum by (code) (increase(cardo_gw_http_requests_total{selector}[{window}]))",
                cancellationToken);
            var connTask = promClient.QueryInstantAsync(
                $"sum(cardo_gw_connections{{state=~\"active|reading|writing\",{connSelector.Trim('{', '}')}}})",
                cancellationToken);
            var routeQpsTask = promClient.QueryInstantAsync(
                $"topk(15, sum by (route, service) (rate(cardo_gw_http_requests_total{selector}[{rateWindow}])))",
                cancellationToken);
            var routeErrTask = promClient.QueryInstantAsync(
                $"sum by (route, service) (rate(cardo_gw_http_requests_total{{code=~\"[45]..\",{selector.Trim('{', '}')}}}[{rateWindow}]))",
                cancellationToken);
            var routeP95Task = promClient.QueryInstantAsync(
                $"histogram_quantile(0.95, sum by (le, route, service) (rate(cardo_gw_http_latency_bucket{selector}[{rateWindow}])))",
                cancellationToken);

            await Task.WhenAll(
                statusTask, p50Task, p95Task, p99Task, bwTask,
                totalIncTask, connTask, routeQpsTask, routeErrTask, routeP95Task);

            var hasVm = statusTask.Result.Count > 0 || bwTask.Result.Count > 0 || totalIncTask.Result.Count > 0;
            if (!hasVm)
            {
                return FallbackResponse(deploymentId, window, stepSeconds, instances, authByBucket, authReasons);
            }

            var map = new SortedDictionary<DateTimeOffset, MutableGwPoint>();
            foreach (var s in statusTask.Result)
            {
                var code = s.Metric.GetValueOrDefault("code", string.Empty);
                foreach (var (ts, val) in s.Points)
                {
                    var pt = GetOrAdd(map, ts);
                    var v = Math.Max(0, val);
                    pt.Qps += v;
                    if (code.StartsWith('2')) pt.S2 += v;
                    else if (code.StartsWith('3')) pt.S3 += v;
                    else if (code.StartsWith('4')) pt.S4 += v;
                    else if (code.StartsWith('5')) pt.S5 += v;
                }
            }

            MergeScalar(map, p50Task.Result, (pt, v) => pt.P50 = v);
            MergeScalar(map, p95Task.Result, (pt, v) => pt.P95 = v);
            MergeScalar(map, p99Task.Result, (pt, v) => pt.P99 = v);
            foreach (var s in bwTask.Result)
            {
                var isIngress = string.Equals(s.Metric.GetValueOrDefault("type"), "ingress", StringComparison.OrdinalIgnoreCase);
                foreach (var (ts, val) in s.Points)
                {
                    var pt = GetOrAdd(map, ts);
                    if (isIngress) pt.In += Math.Max(0, val);
                    else pt.Out += Math.Max(0, val);
                }
            }

            foreach (var (ts, (req, den)) in authByBucket)
            {
                var pt = GetOrAdd(map, ts);
                pt.AuthReq += req;
                pt.AuthDenied += den;
            }

            long t2 = 0, t3 = 0, t4 = 0, t5 = 0;
            foreach (var s in totalIncTask.Result)
            {
                var code = s.Metric.GetValueOrDefault("code", string.Empty);
                var count = (long)Math.Round(Math.Max(0, s.Value));
                if (code.StartsWith('2')) t2 += count;
                else if (code.StartsWith('3')) t3 += count;
                else if (code.StartsWith('4')) t4 += count;
                else if (code.StartsWith('5')) t5 += count;
            }

            var totalReq = t2 + t3 + t4 + t5;
            var errRate = totalReq > 0 ? Math.Round((t4 + t5) / (double)totalReq, 4) : 0;
            var last = map.Count > 0 ? map.Values.Last() : new MutableGwPoint();
            var activeConns = connTask.Result.Count > 0 ? Math.Max(0, Math.Round(connTask.Result[0].Value)) : 0;

            var errByRoute = routeErrTask.Result.ToDictionary(
                s => RouteKey(s.Metric), s => Math.Max(0, s.Value), StringComparer.Ordinal);
            var p95ByRoute = routeP95Task.Result.ToDictionary(
                s => RouteKey(s.Metric), s => Math.Max(0, s.Value), StringComparer.Ordinal);
            var topRoutes = routeQpsTask.Result
                .OrderByDescending(s => s.Value)
                .Select(s =>
                {
                    var key = RouteKey(s.Metric);
                    var qps = Math.Max(0, s.Value);
                    var err = errByRoute.GetValueOrDefault(key);
                    return new GatewayRouteMetricItem(
                        s.Metric.GetValueOrDefault("route", "default"),
                        s.Metric.GetValueOrDefault("service", string.Empty),
                        Math.Round(qps, 2),
                        qps > 0 ? Math.Round(Math.Clamp(err / qps, 0, 1), 4) : 0,
                        Math.Round(p95ByRoute.GetValueOrDefault(key), 2));
                })
                .ToList();

            var points = map.Select(kv => new GatewayDetailedPoint(
                kv.Key,
                Math.Round(kv.Value.Qps, 2),
                Math.Round(kv.Value.S2, 2),
                Math.Round(kv.Value.S3, 2),
                Math.Round(kv.Value.S4, 2),
                Math.Round(kv.Value.S5, 2),
                Math.Round(kv.Value.P50, 2),
                Math.Round(kv.Value.P95, 2),
                Math.Round(kv.Value.P99, 2),
                Math.Round(kv.Value.In, 2),
                Math.Round(kv.Value.Out, 2),
                Math.Round(kv.Value.AuthReq, 2),
                Math.Round(kv.Value.AuthDenied, 2))).ToList();

            return new GatewayDetailedMetricsResponse(
                deploymentId, window, stepSeconds, true,
                Math.Round(last.Qps, 2), totalReq, t2, t3, t4, t5, errRate,
                Math.Round(last.P50, 2), Math.Round(last.P95, 2), Math.Round(last.P99, 2),
                Math.Round(last.In, 2), Math.Round(last.Out, 2), activeConns,
                instances, points, topRoutes, authReasons);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return FallbackResponse(deploymentId, window, stepSeconds, instances, authByBucket, authReasons);
        }
    }
}
