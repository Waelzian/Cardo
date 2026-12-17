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
        + "|net_rx_bytes_total|net_tx_bytes_total|disk_io_read_bytes|disk_io_write_bytes"
        + "|disk_total_bytes|disk_used_bytes|disk_max_used_percent|uptime_seconds|process_count)";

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
        ApplySeries(series, buckets);
        return buckets.Values
            .Where(x => x.HasCore)
            .Select(x => x.ToPoint())
            .ToList();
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

        var buckets = new SortedDictionary<DateTime, MutablePoint>();
        ApplySeries(series, buckets);
        return buckets.Values.LastOrDefault(x => x.HasCore)?.ToPoint();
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

    private static void ApplySeries(
        IReadOnlyList<PromSeriesResult> series,
        SortedDictionary<DateTime, MutablePoint> buckets)
    {
        foreach (var s in series)
        {
            if (!s.Metric.TryGetValue("__name__", out var name))
            {
                continue;
            }

            var isDisk = name is "cardo_server_disk_total_bytes" or "cardo_server_disk_used_bytes";
            var mount = s.Metric.GetValueOrDefault("mount") ?? string.Empty;
            var device = s.Metric.GetValueOrDefault("device") ?? string.Empty;

            foreach (var (ts, val) in s.Points)
            {
                if (!buckets.TryGetValue(ts, out var pt))
                {
                    pt = new MutablePoint(ts);
                    buckets[ts] = pt;
                }

                if (isDisk)
                {
                    pt.ApplyDisk(name, mount, device, val);
                }
                else
                {
                    ApplyMetric(pt, name, val);
                }
            }
        }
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
            case "cardo_server_cpu_percent": pt.CpuPercent = val; pt.CpuSet = true; break;
            case "cardo_server_memory_used_bytes": pt.MemoryUsedBytes = (long)Math.Max(0, val); pt.MemoryUsedSet = true; break;
            case "cardo_server_memory_total_bytes": pt.MemoryTotalBytes = (long)Math.Max(0, val); pt.MemoryTotalSet = true; break;
            case "cardo_server_memory_available_bytes": pt.MemoryAvailableBytes = (long)Math.Max(0, val); pt.MemoryAvailableSet = true; break;
            case "cardo_server_swap_used_bytes": pt.SwapUsedBytes = (long)Math.Max(0, val); break;
            case "cardo_server_load_1m": pt.Load1m = val; pt.Load1Set = true; break;
            case "cardo_server_load_5m": pt.Load5m = val; break;
            case "cardo_server_load_15m": pt.Load15m = val; break;
            case "cardo_server_net_rx_bytes_sec": pt.NetRxBytesSec = val; break;
            case "cardo_server_net_tx_bytes_sec": pt.NetTxBytesSec = val; break;
            case "cardo_server_net_rx_bytes_total": pt.NetRxBytesTotal = (long)Math.Max(0, val); break;
            case "cardo_server_net_tx_bytes_total": pt.NetTxBytesTotal = (long)Math.Max(0, val); break;
            case "cardo_server_disk_io_read_bytes": pt.DiskIoReadBytes = (long)Math.Max(0, val); break;
            case "cardo_server_disk_io_write_bytes": pt.DiskIoWriteBytes = (long)Math.Max(0, val); break;
            case "cardo_server_uptime_seconds": pt.UptimeSeconds = (long)Math.Max(0, val); pt.UptimeSet = true; break;
            case "cardo_server_process_count": pt.ProcessCount = (int)Math.Max(0, val); pt.ProcessSet = true; break;
            // disk_max_used_percent 只用于告警查询；磁盘列表来自带 label 的真实磁盘指标。
        }
    }

    private sealed class MutableDisk
    {
        public string Mount { get; init; } = string.Empty;
        public string Device { get; init; } = string.Empty;
        public long TotalBytes { get; set; }
        public long UsedBytes { get; set; }
    }

    private sealed class MutablePoint(DateTime sampledAt)
    {
        private readonly Dictionary<string, MutableDisk> _disks = new(StringComparer.Ordinal);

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
        public long NetRxBytesTotal { get; set; }
        public long NetTxBytesTotal { get; set; }
        public long DiskIoReadBytes { get; set; }
        public long DiskIoWriteBytes { get; set; }
        public long UptimeSeconds { get; set; }
        public int ProcessCount { get; set; }

        public bool CpuSet { get; set; }
        public bool MemoryUsedSet { get; set; }
        public bool MemoryTotalSet { get; set; }
        public bool MemoryAvailableSet { get; set; }
        public bool Load1Set { get; set; }
        public bool UptimeSet { get; set; }
        public bool ProcessSet { get; set; }

        public bool HasCore => CpuSet && MemoryUsedSet && MemoryTotalSet
                               && MemoryAvailableSet && Load1Set && UptimeSet && ProcessSet;

        public void ApplyDisk(string name, string mount, string device, double value)
        {
            var key = mount + "\u0000" + device;
            if (!_disks.TryGetValue(key, out var disk))
            {
                disk = new MutableDisk { Mount = mount, Device = device };
                _disks[key] = disk;
            }

            if (name == "cardo_server_disk_total_bytes")
            {
                disk.TotalBytes = (long)Math.Max(0, value);
            }
            else
            {
                disk.UsedBytes = (long)Math.Max(0, value);
            }
        }

        public ServerMetricPoint ToPoint()
        {
            var disks = _disks.Values
                .Where(disk => disk.TotalBytes > 0)
                .Select(disk => new ServerDiskUsageResponse(
                    disk.Mount,
                    disk.Device,
                    disk.TotalBytes,
                    disk.UsedBytes,
                    disk.TotalBytes > 0 ? disk.UsedBytes * 100.0 / disk.TotalBytes : 0))
                .ToList();

            return new ServerMetricPoint(
                SampledAt, CpuPercent, MemoryUsedBytes, MemoryTotalBytes, MemoryAvailableBytes,
                SwapUsedBytes, Load1m, Load5m, Load15m, NetRxBytesSec, NetTxBytesSec,
                NetRxBytesTotal, NetTxBytesTotal, DiskIoReadBytes, DiskIoWriteBytes,
                disks, UptimeSeconds, ProcessCount);
        }
    }
}
