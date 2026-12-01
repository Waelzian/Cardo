namespace Cardo.ServerControl.Contracts;

/// <summary>会话控制、终端录制与文件传输的运行时参数，绑定 <c>Server</c> 配置节。</summary>
public sealed class ServerRecordingOptions
{
    public const string SectionName = "Server";

    /// <summary>asciicast v2 录制文件根目录；相对路径按进程当前目录解析。</summary>
    public string RecordingsPath { get; set; } = "recordings";

    /// <summary>Web 终端空闲超时（秒）。</summary>
    public int TerminalIdleTimeoutSeconds { get; set; } = 900;

    /// <summary>一次性 WebSocket ticket 有效期（秒）。</summary>
    public int TerminalTicketSeconds { get; set; } = 30;

    /// <summary>等待代理响应的默认超时（秒）。</summary>
    public int AgentRequestTimeoutSeconds { get; set; } = 30;

    /// <summary>文件分块大小（字节）。</summary>
    public int FileChunkBytes { get; set; } = 262144;

    /// <summary>单次上传上限（字节）。</summary>
    public long MaxUploadBytes { get; set; } = 512L * 1024 * 1024;

    /// <summary>WebSocket Origin 允许列表；同源总是允许。</summary>
    public string[] WebSocketAllowedOrigins { get; set; } = [];
}

public sealed record ServerServiceInfo(
    string Name,
    string DisplayName,
    string Status,
    string Description);

public sealed record ServerContainerInfo(
    string Id,
    string Name,
    string Image,
    string State,
    string Status,
    string CreatedAt);

public sealed record ServerInventoryResponse(
    Guid ServerId,
    bool Online,
    DateTimeOffset? CollectedAt,
    IReadOnlyList<ServerServiceInfo> Services,
    IReadOnlyList<ServerContainerInfo> Containers,
    string? Error);

public sealed record CreateServerCommandRequest(string Action, string Target, string? Reason);

public sealed record ServerCommandDecisionRequest(string? Reason);

public sealed record ServerCommandResponse(
    Guid Id,
    Guid ServerId,
    string Action,
    string Target,
    string Status,
    bool ApprovalRequired,
    Guid? RequestedByUserId,
    string? RequestedByName,
    DateTimeOffset RequestedAt,
    Guid? ApprovedByUserId,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    int? ExitCode,
    string? Output,
    string? Error,
    string? Reason);

public sealed record ServerCommandListResponse(IReadOnlyList<ServerCommandResponse> Items);

public sealed record ServerContainerLogsResponse(string ContainerId, int TailLines, string Text);
