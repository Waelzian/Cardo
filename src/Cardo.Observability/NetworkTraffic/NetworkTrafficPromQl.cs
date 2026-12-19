namespace Cardo.Observability.NetworkTraffic;

internal static class NetworkTrafficPromQl
{
    internal const string HttpPortsRegex = "80|443|8080|8443|9080|9443|5080|5081";

    internal static List<TrafficBreakdownItem> BuildBreakdowns(
        IReadOnlyList<PromVectorSample> rates,
        IReadOnlyList<PromVectorSample> totals,
        string fallbackLabel,
        double grandTotalRate,
        Func<IReadOnlyDictionary<string, string>, string> labelSelector,
        Func<IReadOnlyDictionary<string, string>, string>? keySelector = null)
    {
        var resolveKey = keySelector ?? (m => m.GetValueOrDefault(fallbackLabel, "unknown"));
        var totalMap = totals.ToDictionary(s => resolveKey(s.Metric), s => Math.Max(0, s.Value), StringComparer.Ordinal);

        return rates
            .OrderByDescending(s => s.Value)
            .Select(s =>
            {
                var key = resolveKey(s.Metric);
                var bps = Math.Max(0, s.Value);
                return new TrafficBreakdownItem(
                    key,
                    labelSelector(s.Metric),
                    Math.Round(bps, 2),
                    (long)Math.Round(totalMap.GetValueOrDefault(key, 0)),
                    grandTotalRate > 0 ? Math.Round(bps / grandTotalRate, 4) : 0);
            })
            .ToList();
    }

    internal static (List<TrafficBreakdownItem> Items, double TotalRps, double ErrRate) BuildServiceBreakdowns(
        IReadOnlyList<PromVectorSample> rpsSamples,
        IReadOnlyList<PromVectorSample> errSamples)
    {
        var errMap = errSamples.ToDictionary(
            s => s.Metric.GetValueOrDefault("service_name", "unknown"),
            s => Math.Max(0, s.Value),
            StringComparer.Ordinal);

        var totalRps = rpsSamples.Sum(s => Math.Max(0, s.Value));
        var totalErr = errSamples.Sum(s => Math.Max(0, s.Value));

        var items = rpsSamples
            .OrderByDescending(s => s.Value)
            .Select(s =>
            {
                var svc = s.Metric.GetValueOrDefault("service_name", "unknown");
                var rps = Math.Max(0, s.Value);
                var err = errMap.GetValueOrDefault(svc, 0);
                return new TrafficBreakdownItem(
                    svc,
                    svc,
                    0,
                    0,
                    totalRps > 0 ? Math.Round(rps / totalRps, 4) : 0,
                    Math.Round(rps, 2),
                    rps > 0 ? Math.Round(Math.Clamp(err / rps, 0, 1), 4) : 0);
            })
            .ToList();

        return (items, totalRps, totalRps > 0 ? Math.Clamp(totalErr / totalRps, 0, 1) : 0);
    }

    internal static void MergeScalarSeries(
        SortedDictionary<DateTimeOffset, (double In, double Out, double Rps, double Err, double P95)> map,
        IReadOnlyList<PromMatrixSeries> seriesList,
        Func<(double In, double Out, double Rps, double Err, double P95), double, (double In, double Out, double Rps, double Err, double P95)> merge)
    {
        if (seriesList.Count == 0)
        {
            return;
        }

        foreach (var (ts, val) in seriesList[0].Points)
        {
            var cur = map.GetValueOrDefault(ts);
            map[ts] = merge(cur, Math.Max(0, val));
        }
    }

    internal static string FlowKey(IReadOnlyDictionary<string, string> m, string groupBy) => groupBy switch
    {
        "port" => $"{m.GetValueOrDefault("transport", "TCP")}:{m.GetValueOrDefault("dst_port", "0")}",
        "protocol" => m.GetValueOrDefault("transport", "TCP"),
        "src_ip" => m.GetValueOrDefault("src_address", "unknown"),
        _ => $"{m.GetValueOrDefault("transport", "TCP")}|{m.GetValueOrDefault("direction", "in")}|{m.GetValueOrDefault("src_address", "")}->{m.GetValueOrDefault("dst_address", "")}:{m.GetValueOrDefault("dst_port", "")}",
    };

    internal static string BuildFlowSelector(NetworkTrafficFilter filter)
        => BuildSelector(filter, includeHttpPorts: false);

    internal static string BuildL7PortSelector(NetworkTrafficFilter filter)
        => BuildSelector(filter, includeHttpPorts: true);

    internal static string BuildL7Selector(NetworkTrafficFilter filter, bool includeStatus)
    {
        var parts = new List<string>(2);
        var svc = ObserverMetricsClient.SanitizeLabelValue(filter.Service, 128);
        if (svc.Length > 0)
        {
            parts.Add($"service_name=\"{svc}\"");
        }

        if (includeStatus)
        {
            parts.Add("http_response_status_code=~\"5..\"");
        }

        return parts.Count == 0 ? string.Empty : "{" + string.Join(",", parts) + "}";
    }

    internal static string NormalizeWindow(string? raw) => (raw ?? "15m").Trim().ToLowerInvariant() switch
    {
        "1h" => "1h",
        "6h" => "6h",
        "24h" => "24h",
        "7d" => "7d",
        _ => "15m",
    };

    internal static string NormalizeGroupBy(string? raw) => (raw ?? "flow").Trim().ToLowerInvariant() switch
    {
        "port" => "port",
        "protocol" => "protocol",
        "src_ip" => "src_ip",
        "service" => "service",
        _ => "flow",
    };

    internal static (TimeSpan Span, int StepSeconds, string RateWindow) ResolveWindowSpec(string window) => window switch
    {
        "1h" => (TimeSpan.FromHours(1), 30, "1m"),
        "6h" => (TimeSpan.FromHours(6), 120, "2m"),
        "24h" => (TimeSpan.FromHours(24), 300, "5m"),
        "7d" => (TimeSpan.FromDays(7), 1800, "30m"),
        _ => (TimeSpan.FromMinutes(15), 15, "1m"),
    };

    private static string BuildSelector(NetworkTrafficFilter filter, bool includeHttpPorts)
    {
        var parts = new List<string>(4);
        var proto = ObserverMetricsClient.SanitizeLabelValue(filter.Protocol, 16).ToUpperInvariant();
        if (proto is "TCP" or "UDP")
        {
            parts.Add($"transport=\"{proto}\"");
        }

        var port = ObserverMetricsClient.SanitizeLabelValue(filter.Port, 8);
        if (port.Length > 0 && port.All(char.IsAsciiDigit))
        {
            parts.Add($"dst_port=\"{port}\"");
        }
        else if (includeHttpPorts)
        {
            parts.Add($"dst_port=~\"{HttpPortsRegex}\"");
        }

        var dir = ObserverMetricsClient.SanitizeLabelValue(filter.Direction, 16).ToLowerInvariant();
        if (dir is "inbound" or "outbound")
        {
            parts.Add($"direction=\"{dir}\"");
        }

        var iface = ObserverMetricsClient.SanitizeLabelValue(filter.Iface, 64);
        if (iface.Length > 0)
        {
            parts.Add($"iface=\"{iface}\"");
        }

        return parts.Count == 0 ? string.Empty : "{" + string.Join(",", parts) + "}";
    }
}
