using Cardo.ServerControl.Infrastructure;

namespace Cardo.ServerControl.Contracts;

public sealed class ServerOptions
{
    public const string SectionName = "Server:Agents";

    /// <summary>最后心跳距今超过该秒数视为离线。</summary>
    public int OfflineAfterSeconds { get; set; } = 45;

    /// <summary>协议 v4 会话应用层心跳周期（秒）。</summary>
    public int HeartbeatIntervalSeconds { get; set; } = 10;

    /// <summary>入网 token 有效期（分钟）。</summary>
    public int EnrollmentTokenMinutes { get; set; } = 15;

    /// <summary>服务器代理客户端证书有效期（天）。</summary>
    public int CertificateLifetimeDays { get; set; } = 30;

    /// <summary>面板代理监听地址，写入入网响应供代理直接使用。</summary>
    public string PublicUrl { get; set; } = "https://127.0.0.1:5443";

    /// <summary>Agent 发行包目录；相对路径按进程当前目录解析。</summary>
    public string AgentReleasesPath { get; set; } = "agent-releases";
}

public sealed record ServerAgentStatusResponse(
    string Status,
    string? AgentVersion,
    string? Os,
    string? Arch,
    string? Kernel,
    int CpuCores,
    long MemoryTotalBytes,
    string? HostInstance,
    DateTimeOffset? ConnectedAt,
    DateTimeOffset? LastHeartbeatAt,
    string? LastError,
    int ReportIntervalSeconds,
    IReadOnlyList<string> FilesRoots,
    IReadOnlyList<string> Capabilities,
    bool DockerAvailable,
    string? DockerVersion,
    string? DockerApiVersion,
    string? DockerOs,
    ServerCapabilityManifest? CapabilityManifest = null);

public sealed record ServerResponse(
    Guid Id,
    string Name,
    string? Hostname,
    string? DisplayAddress,
    string? PrivateIp,
    string? TunnelIp,
    string? PublicIp,
    IReadOnlyList<string> Tags,
    bool ReadOnly,
    bool MaintenanceMode,
    bool FilesEnabled,
    bool TerminalEnabled,
    IReadOnlyList<string> ApprovalActions,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    ServerAgentStatusResponse? Agent);

public sealed record ServerListResponse(IReadOnlyList<ServerResponse> Items, string? NextCursor);

/// <summary>全局服务器状态摘要；由数据库聚合，避免前端只统计当前页。</summary>
public sealed record ServerSummaryResponse(
    long Total,
    long Online,
    long Offline,
    long Degraded,
    long PendingApprovals);

public sealed record ServerListQuery(
    int? Limit,
    string? Cursor,
    string? Status,
    string? Tag,
    string? Q);

public sealed record CreateServerRequest(
    string Name,
    string? Hostname,
    string? DisplayAddress,
    string? PrivateIp,
    string? TunnelIp,
    string? PublicIp,
    IReadOnlyList<string>? Tags,
    bool? ReadOnly,
    bool? MaintenanceMode,
    bool? FilesEnabled,
    bool? TerminalEnabled,
    IReadOnlyList<string>? ApprovalActions);

public sealed record UpdateServerRequest(
    string Name,
    string? Hostname,
    string? DisplayAddress,
    string? PrivateIp,
    string? TunnelIp,
    string? PublicIp,
    IReadOnlyList<string>? Tags,
    bool ReadOnly,
    bool MaintenanceMode,
    bool FilesEnabled,
    bool TerminalEnabled,
    IReadOnlyList<string>? ApprovalActions,
    string Status);

public sealed record ServerAgentCertificateResponse(
    string Serial,
    string? PreviousSerial,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt);

public sealed record ServerEnrollmentTokenResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    string PanelUrl,
    string? ServerCertificateSha256);

/// <summary>服务器表单默认值；API 与面板共用，避免入口不同导致创建结果不同。</summary>
public sealed record ServerDefaultsResponse(
    bool ReadOnly,
    bool MaintenanceMode,
    bool FilesEnabled,
    bool TerminalEnabled,
    IReadOnlyList<string> ApprovalActions);

public static class ServerDefaults
{
    public static ServerDefaultsResponse Create()
        => new(
            ReadOnly: true,
            MaintenanceMode: false,
            FilesEnabled: false,
            TerminalEnabled: false,
            ApprovalActions: ServerActions.DefaultApprovals);
}

public sealed record ServerEnrollmentRequest(
    string Token,
    string? Name,
    string AgentVersion,
    string Os,
    string Arch,
    string CsrPem);

public sealed record ServerEnrollmentResponse(
    Guid ServerId,
    string CertificatePem,
    string CaPem,
    DateTimeOffset ExpiresAt);

public sealed record ServerDiskUsageResponse(
    string Mount,
    string Device,
    long TotalBytes,
    long UsedBytes,
    double UsedPercent);

public sealed record ServerMetricSampleResponse(
    DateTimeOffset SampledAt,
    double CpuUsedPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    long MemoryAvailableBytes,
    long SwapUsedBytes,
    double Load1,
    double Load5,
    double Load15,
    IReadOnlyList<ServerDiskUsageResponse> DiskUsedPercent,
    long DiskIoReadBytes,
    long DiskIoWriteBytes,
    long NetworkRxBytes,
    long NetworkTxBytes,
    double NetRxBytesSec,
    double NetTxBytesSec,
    long UptimeSeconds,
    int ProcessCount);

public sealed record ServerTelemetryResponse(
    ServerAgentStatusResponse? Agent,
    string Window,
    DateTimeOffset From,
    DateTimeOffset To,
    int BucketSeconds,
    ServerMetricSampleResponse? Latest,
    IReadOnlyList<ServerMetricSampleResponse> Samples);

public sealed record ServerInterfacePointResponse(
    DateTimeOffset SampledAt,
    double RxBytesSec,
    double TxBytesSec);

public sealed record ServerInterfaceSummaryResponse(
    string Iface,
    double RxBytesSec,
    double TxBytesSec,
    long RxTotalBytes,
    long TxTotalBytes,
    IReadOnlyList<ServerInterfacePointResponse> Points);

public sealed record ServerInterfacesResponse(
    string Window,
    IReadOnlyList<ServerInterfaceSummaryResponse> Interfaces);
