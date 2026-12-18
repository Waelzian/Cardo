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
    string DstLabel,
    double[] DstCoords,
    bool IsAttack,
    string? RejectReason,
    string? SamplePath,
    long Count);

/// <summary>总量指标；状态码分桶用于大屏右侧状态分布，可选包含 eBPF 实时带宽。</summary>
public sealed record RealtimeTrafficSummary(
    long TotalQps,
    long BlockedQps,
    int Arcs,
    int Unresolved,
    long Status2xx = 0,
    long Status3xx = 0,
    long Status4xx = 0,
    long Status5xx = 0,
    long BytesInPerSec = 0,
    long BytesOutPerSec = 0,
    int ActiveFlowCount = 0);

/// <summary>实时 Top 路由/路径排行。</summary>
public sealed record RealtimeTopRoute(
    string Path,
    string? RouteId,
    string? GatewayId,
    string GatewayLabel,
    long Qps,
    long BlockedQps);

/// <summary>实时 Top 来源 IP 排行。</summary>
public sealed record RealtimeTopIp(
    string Ip,
    string Label,
    string Country,
    bool IsCn,
    bool IsPrivate,
    long Qps,
    long BlockedQps,
    bool IsAttack);

/// <summary>网关节点实时负载与坐标，供大屏渲染脉冲枢纽点位。</summary>
public sealed record RealtimeGatewayLoad(
    string GatewayId,
    string Label,
    double[] Coords,
    long Qps,
    long BlockedQps);

/// <summary>SSE <c>traffic_frame</c> 的完整载荷；字段与任务书一致并补充国内筛选标记。</summary>
public sealed record RealtimeTrafficFrame(
    long Timestamp,
    DateTimeOffset ServerTime,
    bool Sampled,
    bool Degraded,
    RealtimeTrafficSummary Summary,
    IReadOnlyList<RealtimeTrafficArc> Arcs,
    IReadOnlyList<RealtimeTopRoute> TopRoutes,
    IReadOnlyList<RealtimeTopIp> TopIps,
    IReadOnlyList<RealtimeGatewayLoad> Gateways);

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
    double MinSampleRate,
    double Status2xx,
    double Status3xx,
    double Status4xx,
    double Status5xx)
{
    public static readonly RealtimeTrafficTotals Empty = new(0, 0, 0, 0, 0, 0, 0);
}

/// <summary>按路径 + 网关聚合的路由排行原始行；网关名在组装帧时解析。</summary>
internal sealed record RealtimeRouteRow(
    string Path,
    string RouteId,
    string GatewayId,
    double Qps,
    double BlockedQps);
