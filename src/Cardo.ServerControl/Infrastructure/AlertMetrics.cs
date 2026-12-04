namespace Cardo.ServerControl.Infrastructure;

/// <summary>
/// 告警指标白名单；列名是固定 SQL 片段，绝不接受客户端列名。
/// 只收录可比较的瞬时值/速率：累计计数器（disk.io_*、uptime.seconds）不适合做阈值告警，故不在此列。
/// </summary>
public sealed record AlertMetricDefinition(
    string Key,
    string Column,
    string Unit,
    bool IsDiskPercent = false);

public static class AlertMetrics
{
    public static readonly IReadOnlyList<AlertMetricDefinition> All =
    [
        new("cpu.used_percent", "cpu_percent", "%"),
        new("memory.used_bytes", "memory_used_bytes", "B"),
        new("memory.available_bytes", "memory_available_bytes", "B"),
        new("swap.used_bytes", "swap_used_bytes", "B"),
        new("load.1m", "load_1m", ""),
        new("load.5m", "load_5m", ""),
        new("load.15m", "load_15m", ""),
        new("network.rx_bytes", "net_rx_bytes_sec", "B/s"),
        new("network.tx_bytes", "net_tx_bytes_sec", "B/s"),
        new("disk.used_percent", string.Empty, "%", IsDiskPercent: true),
        new("process.count", "process_count", ""),
    ];

    public static AlertMetricDefinition? Find(string? key)
        => All.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.Ordinal));

    public static bool IsValid(string? key) => Find(key) is not null;
}
