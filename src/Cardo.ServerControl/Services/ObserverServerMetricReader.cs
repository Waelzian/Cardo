using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

/// <summary>VictoriaMetrics 读取路径（经 observe-gateway）；按统一模型输出节点遥测曲线与告警序列。</summary>
public sealed class ObserverServerMetricReader(
    ServerMetricObserverStore store) : IServerMetricReader
{
    private const string MetricPattern =
        "cardo_server_(cpu_percent|memory_used_bytes|memory_total_bytes|memory_available_bytes"
        + "|swap_used_bytes|load_1m|load_5m|load_15m|net_rx_bytes_sec|net_tx_bytes_sec"
        + "|disk_max_used_percent|uptime_seconds|process_count)";

    public bool IsAvailable => store.IsConfigured;

    public async Task<IReadOnlyList<ServerMetricPoint>> GetSamplesAsync(
        Guid serverId,
        DateTime from,
        DateTime to,
        bool rollup,
        CancellationToken cancellationToken)
    {
        var selector = $"{{__name__=~\"{MetricPattern}\",server_id=\"{serverId:D}\"}}";
        var spanSeconds = Math.Max(60, (int)(to - from).TotalSeconds);
        var step = rollup
            ? Math.Clamp(spanSeconds / 240, 60, 1800)
            : Math.Clamp(spanSeconds / 360, 15, 60);

        var series = await store.QueryRangeAsync(selector, from, to, step, cancellationToken);
        var buckets = new SortedDictionary<DateTime, MutablePoint>();

        foreach (var s in series)
        {
            if (!s.Metric.TryGetValue("__name__", out var name))
            {
                continue;
            }

            foreach (var (ts, val) in s.Points)
            {
                if (!buckets.TryGetValue(ts, out var pt))
                {
                    pt = new MutablePoint(ts);
                    buckets[ts] = pt;
                }

                ApplyMetric(pt, name, val);
            }
        }

        return buckets.Values.Select(x => x.ToPoint()).ToList();
    }

    public async Task<ServerMetricPoint?> GetLatestAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var selector = $"{{__name__=~\"{MetricPattern}\",server_id=\"{serverId:D}\"}}";
        var series = await store.QueryInstantAsync(selector, cancellationToken);
        if (series.Count == 0)
        {
            return null;
        }

        MutablePoint? pt = null;
        foreach (var s in series)
        {
            if (!s.Metric.TryGetValue("__name__", out var name) || s.Points.Count == 0)
            {
                continue;
            }

            var (ts, val) = s.Points[0];
            pt ??= new MutablePoint(ts);
            if (ts > pt.SampledAt)
            {
                pt.SampledAt = ts;
            }
            ApplyMetric(pt, name, val);
        }

        return pt?.ToPoint();
    }

    public async Task<IReadOnlyDictionary<Guid, List<ServerMetricPointValue>>> QueryRollupPointsAsync(
        IReadOnlyList<Guid> serverIds,
        AlertMetricDefinition metric,
        int limit,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, List<ServerMetricPointValue>>();
        if (serverIds.Count == 0)
        {
            return result;
        }

        var metricName = MapAlertMetricName(metric);
        if (metricName is null)
        {
            return result;
        }

        var idRegex = string.Join("|", serverIds.Select(id => id.ToString("D")));
        var promQl = $"{metricName}{{server_id=~\"{idRegex}\"}}";
        var series = await store.QueryRangeAsync(promQl, from, to, 60, cancellationToken);
        var cap = Math.Clamp(limit, 1, 2000);

        foreach (var s in series)
        {
            if (!s.Metric.TryGetValue("server_id", out var sidRaw) || !Guid.TryParse(sidRaw, out var sid))
            {
                continue;
            }

            var list = s.Points
                .OrderByDescending(p => p.TimestampUtc)
                .Take(cap)
                .Select(p => new ServerMetricPointValue(sid, p.TimestampUtc, p.Value))
                .ToList();
            result[sid] = list;
        }

        return result;
    }

    private static string? MapAlertMetricName(AlertMetricDefinition metric) => metric.Key switch
    {
        "cpu.used_percent" => "cardo_server_cpu_percent",
        "memory.used_bytes" => "cardo_server_memory_used_bytes",
        "memory.available_bytes" => "cardo_server_memory_available_bytes",
        "swap.used_bytes" => "cardo_server_swap_used_bytes",
        "load.1m" => "cardo_server_load_1m",
        "load.5m" => "cardo_server_load_5m",
        "load.15m" => "cardo_server_load_15m",
        "network.rx_bytes" => "cardo_server_net_rx_bytes_sec",
        "network.tx_bytes" => "cardo_server_net_tx_bytes_sec",
        "disk.used_percent" => "cardo_server_disk_max_used_percent",
        "process.count" => "cardo_server_process_count",
        _ => null,
    };

    private static void ApplyMetric(MutablePoint pt, string name, double val)
    {
        switch (name)
        {
            case "cardo_server_cpu_percent": pt.CpuPercent = val; break;
            case "cardo_server_memory_used_bytes": pt.MemoryUsedBytes = (long)Math.Max(0, val); break;
            case "cardo_server_memory_total_bytes": pt.MemoryTotalBytes = (long)Math.Max(0, val); break;
            case "cardo_server_memory_available_bytes": pt.MemoryAvailableBytes = (long)Math.Max(0, val); break;
            case "cardo_server_swap_used_bytes": pt.SwapUsedBytes = (long)Math.Max(0, val); break;
            case "cardo_server_load_1m": pt.Load1m = val; break;
            case "cardo_server_load_5m": pt.Load5m = val; break;
            case "cardo_server_load_15m": pt.Load15m = val; break;
            case "cardo_server_net_rx_bytes_sec": pt.NetRxBytesSec = val; break;
            case "cardo_server_net_tx_bytes_sec": pt.NetTxBytesSec = val; break;
            case "cardo_server_disk_max_used_percent": pt.DiskMaxUsedPercent = val; break;
            case "cardo_server_uptime_seconds": pt.UptimeSeconds = (long)Math.Max(0, val); break;
            case "cardo_server_process_count": pt.ProcessCount = (int)Math.Max(0, val); break;
        }
    }

    private sealed class MutablePoint(DateTime sampledAt)
    {
        public DateTime SampledAt { get; set; } = sampledAt;
        public double CpuPercent { get; set; }
        public long MemoryUsedBytes { get; set; }
        public long MemoryTotalBytes { get; set; }
        public long MemoryAvailableBytes { get; set; }
        public long SwapUsedBytes { get; set; }
        public double Load1m { get; set; }
        public double Load5m { get; set; }
        public double Load15m { get; set; }
        public double NetRxBytesSec { get; set; }
        public double NetTxBytesSec { get; set; }
        public double DiskMaxUsedPercent { get; set; }
        public long UptimeSeconds { get; set; }
        public int ProcessCount { get; set; }

        public ServerMetricPoint ToPoint()
        {
            IReadOnlyList<ServerDiskUsageResponse> disks = DiskMaxUsedPercent > 0
                ? [new ServerDiskUsageResponse("/", "disk_max", 10_000, (long)Math.Round(DiskMaxUsedPercent * 100), DiskMaxUsedPercent)]
                : [];

            return new ServerMetricPoint(
                SampledAt, CpuPercent, MemoryUsedBytes, MemoryTotalBytes, MemoryAvailableBytes,
                SwapUsedBytes, Load1m, Load5m, Load15m, NetRxBytesSec, NetTxBytesSec,
                0, 0, 0, 0, disks, UptimeSeconds, ProcessCount);
        }
    }
}
