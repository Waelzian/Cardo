namespace Cardo.Observability.NetworkTraffic;

public sealed partial class NetworkTrafficQueryService
{
    public async Task<NetworkTrafficSeriesResponse> GetSeriesAsync(
        string? windowRaw,
        NetworkTrafficFilter filter,
        CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(cancellationToken);
        var window = NetworkTrafficPromQl.NormalizeWindow(windowRaw);
        if (UseAgentSource(filter, status.Available))
        {
            return await GetAgentSeriesAsync(window, filter, cancellationToken);
        }

        var (span, stepSeconds, rateWindow) = NetworkTrafficPromQl.ResolveWindowSpec(window);
        if (!status.Available)
        {
            return new NetworkTrafficSeriesResponse(false, window, stepSeconds, [], "ebpf", BuildScopeLabel(filter, "ebpf"));
        }

        var to = clock.UtcNow;
        var from = to.Subtract(span);
        var selector = NetworkTrafficPromQl.BuildFlowSelector(filter);
        var l7Selector = NetworkTrafficPromQl.BuildL7Selector(filter, includeStatus: false);
        var l7ErrSelector = NetworkTrafficPromQl.BuildL7Selector(filter, includeStatus: true);

        var bwTask = client.QueryRangeAsync(
            $"sum by (direction) (rate(beyla_network_flow_bytes_total{selector}[{rateWindow}]))",
            from, to, stepSeconds, cancellationToken);
        var rpsTask = client.QueryRangeAsync(
            $"sum(rate(http_server_request_duration_seconds_count{l7Selector}[{rateWindow}]))",
            from, to, stepSeconds, cancellationToken);
        var errTask = client.QueryRangeAsync(
            $"sum(rate(http_server_request_duration_seconds_count{l7ErrSelector}[{rateWindow}]))",
            from, to, stepSeconds, cancellationToken);
        var p95Task = client.QueryRangeAsync(
            $"histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket{l7Selector}[{rateWindow}]))) * 1000",
            from, to, stepSeconds, cancellationToken);

        await Task.WhenAll(bwTask, rpsTask, errTask, p95Task);

        var map = new SortedDictionary<DateTimeOffset, (double In, double Out, double Rps, double Err, double P95)>();
        foreach (var series in bwTask.Result)
        {
            var isOut = string.Equals(series.Metric.GetValueOrDefault("direction"), "outbound", StringComparison.OrdinalIgnoreCase);
            foreach (var (ts, val) in series.Points)
            {
                var cur = map.GetValueOrDefault(ts);
                map[ts] = isOut
                    ? (cur.In, cur.Out + Math.Max(0, val), cur.Rps, cur.Err, cur.P95)
                    : (cur.In + Math.Max(0, val), cur.Out, cur.Rps, cur.Err, cur.P95);
            }
        }

        NetworkTrafficPromQl.MergeScalarSeries(map, rpsTask.Result, (cur, val) => (cur.In, cur.Out, val, cur.Err, cur.P95));
        NetworkTrafficPromQl.MergeScalarSeries(map, errTask.Result, (cur, val) => (cur.In, cur.Out, cur.Rps, val, cur.P95));
        NetworkTrafficPromQl.MergeScalarSeries(map, p95Task.Result, (cur, val) => (cur.In, cur.Out, cur.Rps, cur.Err, val));

        var points = map.Select(kv => new NetworkTrafficSeriesPoint(
            kv.Key,
            Math.Round(kv.Value.In, 2),
            Math.Round(kv.Value.Out, 2),
            Math.Round(kv.Value.Rps, 2),
            kv.Value.Rps > 0 ? Math.Round(Math.Clamp(kv.Value.Err / kv.Value.Rps, 0, 1), 4) : 0,
            Math.Round(kv.Value.P95, 2))).ToList();

        return new NetworkTrafficSeriesResponse(true, window, stepSeconds, points, "ebpf", BuildScopeLabel(filter, "ebpf"));
    }

    public async Task<NetworkTrafficFlowsResponse> GetFlowsAsync(
        string? windowRaw,
        string? groupByRaw,
        NetworkTrafficFilter filter,
        int limit,
        CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(cancellationToken);
        var window = NetworkTrafficPromQl.NormalizeWindow(windowRaw);
        var groupBy = NetworkTrafficPromQl.NormalizeGroupBy(groupByRaw);
        var take = Math.Clamp(limit, 1, 100);
        if (UseAgentSource(filter, status.Available))
        {
            return await GetAgentFlowsAsync(window, filter, take, cancellationToken);
        }

        if (!status.Available)
        {
            return new NetworkTrafficFlowsResponse(false, window, groupBy, []);
        }

        if (groupBy == "service")
        {
            return await GetServiceFlowsAsync(window, filter, take, cancellationToken);
        }

        var selector = NetworkTrafficPromQl.BuildFlowSelector(filter);
        var byLabels = groupBy switch
        {
            "port" => "dst_port, transport",
            "protocol" => "transport",
            "src_ip" => "src_address",
            _ => "src_address, dst_address, dst_port, transport, direction",
        };

        var rateTask = client.QueryInstantAsync(
            $"topk({take}, sum by ({byLabels}) (rate(beyla_network_flow_bytes_total{selector}[2m])))",
            cancellationToken);
        var totalTask = client.QueryInstantAsync(
            $"topk({take}, sum by ({byLabels}) (increase(beyla_network_flow_bytes_total{selector}[{window}])))",
            cancellationToken);
        var longTask = groupBy == "flow"
            ? client.QueryInstantAsync(
                $"count_over_time((sum by ({byLabels}) (rate(beyla_network_flow_bytes_total{selector}[1m])) > 0)[5m:1m]) >= 3",
                cancellationToken)
            : Task.FromResult<IReadOnlyList<PromVectorSample>>([]);

        await Task.WhenAll(rateTask, totalTask, longTask);

        var totalMap = totalTask.Result.ToDictionary(
            s => NetworkTrafficPromQl.FlowKey(s.Metric, groupBy),
            s => Math.Max(0, s.Value),
            StringComparer.Ordinal);
        var longLivedSet = longTask.Result
            .Select(s => NetworkTrafficPromQl.FlowKey(s.Metric, groupBy))
            .ToHashSet(StringComparer.Ordinal);

        var sumRate = rateTask.Result.Sum(s => Math.Max(0, s.Value));
        var items = rateTask.Result
            .OrderByDescending(s => s.Value)
            .Take(take)
            .Select(s =>
            {
                var key = NetworkTrafficPromQl.FlowKey(s.Metric, groupBy);
                var bps = Math.Max(0, s.Value);
                var bytes = (long)Math.Round(totalMap.GetValueOrDefault(key, 0));
                return new NetworkTrafficFlowItem(
                    key,
                    s.Metric.GetValueOrDefault("src_address"),
                    s.Metric.GetValueOrDefault("dst_address"),
                    s.Metric.GetValueOrDefault("dst_port"),
                    s.Metric.GetValueOrDefault("transport", groupBy == "src_ip" ? "ALL" : "TCP"),
                    s.Metric.GetValueOrDefault("direction", "all"),
                    null,
                    Math.Round(bps, 2),
                    bytes,
                    sumRate > 0 ? Math.Round(bps / sumRate, 4) : 0,
                    longLivedSet.Contains(key));
            })
            .ToList();

        return new NetworkTrafficFlowsResponse(true, window, groupBy, items);
    }

    private async Task<NetworkTrafficFlowsResponse> GetServiceFlowsAsync(
        string window,
        NetworkTrafficFilter filter,
        int take,
        CancellationToken cancellationToken)
    {
        var l7Selector = NetworkTrafficPromQl.BuildL7Selector(filter, includeStatus: false);
        var svcTask = client.QueryInstantAsync(
            $"topk({take}, sum by (service_name, http_route) (rate(http_server_request_duration_seconds_count{l7Selector}[2m])))",
            cancellationToken);
        var cntTask = client.QueryInstantAsync(
            $"topk({take}, sum by (service_name, http_route) (increase(http_server_request_duration_seconds_count{l7Selector}[{window}])))",
            cancellationToken);

        await Task.WhenAll(svcTask, cntTask);
        var cntMap = cntTask.Result.ToDictionary(
            s => $"{s.Metric.GetValueOrDefault("service_name", "unknown")}|{s.Metric.GetValueOrDefault("http_route", "/")}",
            s => Math.Max(0, s.Value),
            StringComparer.Ordinal);
        var totalRps = svcTask.Result.Sum(s => Math.Max(0, s.Value));

        var items = svcTask.Result
            .OrderByDescending(s => s.Value)
            .Take(take)
            .Select(s =>
            {
                var svc = s.Metric.GetValueOrDefault("service_name", "unknown");
                var route = s.Metric.GetValueOrDefault("http_route", "/");
                var key = $"{svc}|{route}";
                var rps = Math.Max(0, s.Value);
                return new NetworkTrafficFlowItem(
                    key,
                    null,
                    route,
                    null,
                    "HTTP",
                    "inbound",
                    svc,
                    0,
                    (long)Math.Round(cntMap.GetValueOrDefault(key, 0)),
                    totalRps > 0 ? Math.Round(rps / totalRps, 4) : 0,
                    false,
                    Math.Round(rps, 2));
            })
            .ToList();

        return new NetworkTrafficFlowsResponse(true, window, "service", items);
    }
}
