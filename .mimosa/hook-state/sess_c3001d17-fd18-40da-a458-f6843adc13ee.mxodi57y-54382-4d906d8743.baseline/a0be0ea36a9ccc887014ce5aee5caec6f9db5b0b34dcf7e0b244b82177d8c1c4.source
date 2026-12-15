namespace Cardo.ServerControl.Services;

/// <summary>遥测图表的固定窗口；null 桶表示返回原始采样。</summary>
public sealed record ServerTelemetryWindow(string Key, TimeSpan Span, TimeSpan? Bucket)
{
    public static ServerTelemetryWindow Parse(string? key) => key?.Trim().ToLowerInvariant() switch
    {
        "30m" => new("30m", TimeSpan.FromMinutes(30), null),
        "1h" => new("1h", TimeSpan.FromHours(1), null),
        "6h" => new("6h", TimeSpan.FromHours(6), TimeSpan.FromMinutes(1)),
        "24h" => new("24h", TimeSpan.FromHours(24), TimeSpan.FromMinutes(1)),
        _ => new("10m", TimeSpan.FromMinutes(10), null),
    };
}
