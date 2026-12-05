namespace Cardo.Observability.RealtimeMap.Traffic;

/// <summary>大屏飞线：来源 IP/地名/坐标 → 网关落点。</summary>
public sealed record RealtimeTrafficArc(
    string SrcIp,
    string SrcLabel,
    double[] SrcCoords,
    string SrcCountry,
    bool SrcIsCn,
    bool SrcIsPrivate,
    string? DstGatewayId,
    string? DstEnvironmentId,
    string DstLabel,
    double[] DstCoords,
    bool IsAttack,
    string? RejectReason,
    string? SamplePath,
    long Count);

public sealed record RealtimeTrafficSummary(
    long TotalQps,
    long BlockedQps,
    int Arcs,
    int Unresolved);

/// <summary>SSE <c>traffic_frame</c> 的完整载荷；字段与任务书一致并补充国内筛选标记。</summary>
public sealed record RealtimeTrafficFrame(
    long Timestamp,
    DateTimeOffset ServerTime,
    bool Sampled,
    bool Degraded,
    RealtimeTrafficSummary Summary,
    IReadOnlyList<RealtimeTrafficArc> Arcs);

internal sealed record RealtimeTrafficRow(
    string ClientIp,
    string GatewayId,
    bool IsAttack,
    string? RejectReason,
    string? SamplePath,
    double Count);

internal sealed record RealtimeTrafficTotals(
    double Total,
    double Blocked,
    double MinSampleRate)
{
    public static readonly RealtimeTrafficTotals Empty = new(0, 0, 0);
}
