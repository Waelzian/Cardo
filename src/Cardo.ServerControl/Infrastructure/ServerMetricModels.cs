using System.Text.Json;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Infrastructure;

/// <summary>历史/实时序列的统一读模型；Observer 与 PostgreSQL 都映射到它。</summary>
public sealed record ServerMetricPoint(
    DateTime SampledAt,
    double CpuPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    long MemoryAvailableBytes,
    long SwapUsedBytes,
    double Load1m,
    double Load5m,
    double Load15m,
    double NetRxBytesSec,
    double NetTxBytesSec,
    long NetRxBytesTotal,
    long NetTxBytesTotal,
    long DiskIoReadBytes,
    long DiskIoWriteBytes,
    IReadOnlyList<ServerDiskUsageResponse> Disks,
    long UptimeSeconds,
    int ProcessCount);

/// <summary>告警评估使用的分钟桶值。</summary>
public sealed record ServerMetricPointValue(Guid ServerId, DateTime BucketAt, double Value);

/// <summary>PostgreSQL 行到统一读模型的映射；解析逻辑只保留一份。</summary>
public static class ServerMetricMapping
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ServerMetricPoint FromRow(ServerMetricRow row)
    {
        var (rxTotal, txTotal) = SumNetworks(row.Networks);

        return new ServerMetricPoint(
            row.SampledAt,
            row.CpuPercent,
            row.MemoryUsedBytes,
            row.MemoryTotalBytes,
            row.MemoryAvailableBytes,
            row.SwapUsedBytes,
            row.Load1m,
            row.Load5m,
            row.Load15m,
            row.NetRxBytesSec,
            row.NetTxBytesSec,
            rxTotal,
            txTotal,
            row.DiskIoReadBytes,
            row.DiskIoWriteBytes,
            ParseDisks(row.Disks),
            row.UptimeSeconds,
            row.ProcessCount);
    }

    public static (long Rx, long Tx) SumNetworks(string json)
    {
        var networks = ParseNetworks(json);
        ulong rx = 0;
        ulong tx = 0;
        foreach (var item in networks.Values)
        {
            rx += (ulong)Math.Max(0, item.RxBytes);
            tx += (ulong)Math.Max(0, item.TxBytes);
        }

        return ((long)Math.Min(rx, long.MaxValue), (long)Math.Min(tx, long.MaxValue));
    }

    public static IReadOnlyDictionary<string, (long RxBytes, long TxBytes)> ParseNetworks(string json)
    {
        try
        {
            var networks = JsonSerializer.Deserialize<Dictionary<string, NetworkPayload>>(json, JsonOptions);
            if (networks is null || networks.Count == 0)
            {
                return new Dictionary<string, (long, long)>(StringComparer.Ordinal);
            }

            var result = new Dictionary<string, (long, long)>(networks.Count, StringComparer.Ordinal);
            foreach (var (name, item) in networks)
            {
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                result[name.Trim()] = (
                    (long)Math.Min(item.RxBytes, long.MaxValue),
                    (long)Math.Min(item.TxBytes, long.MaxValue));
            }

            return result;
        }
        catch (JsonException)
        {
            return new Dictionary<string, (long, long)>(StringComparer.Ordinal);
        }
    }

    public static IReadOnlyList<ServerDiskUsageResponse> ParseDisks(string json)
    {
        try
        {
            var items = JsonSerializer.Deserialize<List<DiskPayload>>(json, JsonOptions) ?? [];
            return items
                .Select(item => new ServerDiskUsageResponse(
                    item.Mount ?? string.Empty,
                    item.Device ?? string.Empty,
                    item.TotalBytes,
                    item.UsedBytes,
                    item.TotalBytes > 0 ? (double)item.UsedBytes / item.TotalBytes * 100 : 0))
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static double MaxDiskPercent(IEnumerable<ServerDiskUsageResponse> disks)
        => disks.Select(disk => disk.UsedPercent).DefaultIfEmpty(0).Max();

    private sealed record DiskPayload(string? Mount, string? Device, long TotalBytes, long UsedBytes);

    private sealed record NetworkPayload(ulong RxBytes, ulong TxBytes);
}
