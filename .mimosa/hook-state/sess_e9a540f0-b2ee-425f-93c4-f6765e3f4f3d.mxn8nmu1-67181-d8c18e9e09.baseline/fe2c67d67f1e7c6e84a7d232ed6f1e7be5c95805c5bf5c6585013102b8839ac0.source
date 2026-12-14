using Cardo.Observability.RealtimeMap.Geo;

namespace Cardo.Observability.RealtimeMap.Traffic;

/// <summary>大屏运行状态；订阅者、tick 数与 GeoIP 状态用于验收和页面提示。</summary>
public sealed record RealtimeMapStatus(
    bool Enabled,
    int Subscribers,
    long Ticks,
    DateTimeOffset? LastTickAt,
    string? LastError,
    string Table,
    int Gateways,
    GeoIpStatus Geo);
