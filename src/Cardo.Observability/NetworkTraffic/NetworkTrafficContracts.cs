namespace Cardo.Observability.NetworkTraffic;

public sealed record NetworkTrafficStatus(
    bool Available,
    DateTimeOffset? LastSampleAt,
    int ActiveFlows,
    string Mode,
    string? Error = null);

public sealed record NetworkTrafficOverview(
    bool Available,
    DateTimeOffset? LastSampleAt,
    string Window,
    double BytesInPerSec,
    double BytesOutPerSec,
    long TotalBytesIn,
    long TotalBytesOut,
    int ActiveFlows,
    double L4Share,
    double L7Share,
    double L7Rps,
    double L7ErrorRate,
    double L7P95Ms,
    IReadOnlyList<TrafficBreakdownItem> ByProtocol,
    IReadOnlyList<TrafficBreakdownItem> ByPort,
    IReadOnlyList<TrafficBreakdownItem> ByService,
    string SourceMode = "ebpf",
    string ScopeLabel = "");

public sealed record TrafficBreakdownItem(
    string Key,
    string Label,
    double BytesPerSec,
    long TotalBytes,
    double Share,
    double? Rps = null,
    double? ErrorRate = null);

public sealed record NetworkTrafficSeriesResponse(
    bool Available,
    string Window,
    int StepSeconds,
    IReadOnlyList<NetworkTrafficSeriesPoint> Points,
    string SourceMode = "ebpf",
    string ScopeLabel = "");

public sealed record NetworkTrafficSeriesPoint(
    DateTimeOffset Timestamp,
    double BytesInPerSec,
    double BytesOutPerSec,
    double L7Rps,
    double L7ErrorRate,
    double L7P95Ms);

public sealed record NetworkTrafficFlowsResponse(
    bool Available,
    string Window,
    string GroupBy,
    IReadOnlyList<NetworkTrafficFlowItem> Items);

public sealed record NetworkTrafficFlowItem(
    string Key,
    string? SrcIp,
    string? DstIp,
    string? DstPort,
    string Protocol,
    string Direction,
    string? ServiceName,
    double BytesPerSec,
    long TotalBytes,
    double Share,
    bool LongLived,
    double? Rps = null);

public sealed record NetworkTrafficFilter(
    string? Protocol = null,
    string? Port = null,
    string? Direction = null,
    string? Service = null,
    string? ServerId = null,
    string? Iface = null,
    string? Source = null);

public sealed record TrafficNodeScope(Guid Id, string Name, IReadOnlyList<string> Interfaces);

public sealed record TrafficGatewayScope(Guid Id, string Name);

public sealed record NetworkTrafficScopesResponse(
    IReadOnlyList<TrafficNodeScope> Nodes,
    IReadOnlyList<TrafficGatewayScope> Gateways,
    IReadOnlyList<string> EbpfInterfaces,
    bool EbpfAvailable);

public sealed record RealtimeEbpfSnapshot(
    double BytesInPerSec,
    double BytesOutPerSec,
    int ActiveFlows)
{
    public static readonly RealtimeEbpfSnapshot Empty = new(0, 0, 0);
}
