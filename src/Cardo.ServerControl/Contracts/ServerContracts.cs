namespace Cardo.ServerControl.Contracts;

public sealed class ServerOptions
{
    public const string SectionName = "Server:Agents";

    /// <summary>最后心跳距今超过该秒数视为离线。</summary>
    public int OfflineAfterSeconds { get; set; } = 45;

    /// <summary>入网 token 有效期（分钟）。</summary>
    public int EnrollmentTokenMinutes { get; set; } = 15;

    /// <summary>服务器代理客户端证书有效期（天）。</summary>
    public int CertificateLifetimeDays { get; set; } = 30;

    /// <summary>面板代理监听地址，写入入网响应供代理直接使用。</summary>
    public string PublicUrl { get; set; } = "https://127.0.0.1:5443";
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
    string? LastError);

public sealed record ServerResponse(
    Guid Id,
    string Name,
    string? Hostname,
    string? DisplayAddress,
    Guid? EnvironmentId,
    IReadOnlyList<string> Tags,
    bool ReadOnly,
    bool FilesEnabled,
    bool TerminalEnabled,
    IReadOnlyList<string> ApprovalActions,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    ServerAgentStatusResponse? Agent);

public sealed record ServerListResponse(IReadOnlyList<ServerResponse> Items);

public sealed record CreateServerRequest(
    string Name,
    string? Hostname,
    string? DisplayAddress,
    Guid? EnvironmentId,
    IReadOnlyList<string>? Tags,
    bool ReadOnly,
    bool FilesEnabled,
    bool TerminalEnabled,
    IReadOnlyList<string>? ApprovalActions);

public sealed record UpdateServerRequest(
    string Name,
    string? Hostname,
    string? DisplayAddress,
    Guid? EnvironmentId,
    IReadOnlyList<string>? Tags,
    bool ReadOnly,
    bool FilesEnabled,
    bool TerminalEnabled,
    IReadOnlyList<string>? ApprovalActions,
    string Status);

public sealed record ServerAgentCertificateResponse(
    string Serial,
    string? PreviousSerial,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt);

public sealed record ServerEnrollmentTokenResponse(
    string Token,
    DateTimeOffset ExpiresAt,
    string PanelUrl,
    string? ServerCertificateSha256);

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

public sealed record ServerMetricSampleResponse(
    DateTimeOffset SampledAt,
    double CpuPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    double Load1m,
    double NetRxBytesSec,
    double NetTxBytesSec,
    string Disks);

public sealed record ServerTelemetryResponse(
    ServerAgentStatusResponse? Agent,
    IReadOnlyList<ServerMetricSampleResponse> Samples);
