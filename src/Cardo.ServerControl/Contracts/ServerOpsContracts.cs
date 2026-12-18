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

    /// <summary>下载/日志流相邻数据帧的最大空闲时间（秒）；超时终止并记失败。</summary>
    public int StreamIdleTimeoutSeconds { get; set; } = 60;

    /// <summary>文件分块大小（字节）。</summary>
    public int FileChunkBytes { get; set; } = 262144;

    /// <summary>单次上传上限（字节）。</summary>
    public long MaxUploadBytes { get; set; } = 512L * 1024 * 1024;

    /// <summary>WebSocket Origin 允许列表；同源总是允许。</summary>
    public string[] WebSocketAllowedOrigins { get; set; } = [];

    /// <summary>单个代理连接的出站消息队列长度。</summary>
    public int AgentOutboundCapacity { get; set; } = 64;

    /// <summary>单个流式订阅的消息队列长度。</summary>
    public int AgentStreamCapacity { get; set; } = 32;

    /// <summary>流式消费者写入阻塞超过该秒数即中断该流。</summary>
    public int AgentStreamStallSeconds { get; set; } = 10;

    /// <summary>单次终端录制的字节上限；超限后停止录制并标记 truncated。</summary>
    public long MaxRecordingBytes { get; set; } = 64L * 1024 * 1024;

    /// <summary>每服务器并发终端会话上限。</summary>
    public int MaxTerminalSessionsPerServer { get; set; } = 3;

    /// <summary>每服务器并发上传/下载上限。</summary>
    public int MaxConcurrentTransfersPerServer { get; set; } = 4;

    /// <summary>命令 running 状态的最长存活时间（秒），超时由对账任务收敛。</summary>
    public int CommandRunningTimeoutSeconds { get; set; } = 300;

    /// <summary>待审批命令超时时间（小时）；超时后按失败收敛并审计。</summary>
    public int PendingApprovalExpiryHours { get; set; } = 24;

    /// <summary>排队命令最长等待时间（小时）；超时后按失败收敛并审计。</summary>
    public int QueuedCommandExpiryHours { get; set; } = 24;

    /// <summary>传输 pending 状态的最长存活时间（秒）。</summary>
    public int TransferPendingTimeoutSeconds { get; set; } = 1800;

    /// <summary>文件浏览是否写审计。</summary>
    public bool AuditFileBrowsing { get; set; } = true;
}

/// <summary>台账保留策略，绑定 <c>Server:Retention</c> 配置节。</summary>
public sealed class ServerRetentionOptions
{
    public const string SectionName = "Server:Retention";

    /// <summary>命令台账保留天数。</summary>
    public int CommandDays { get; set; } = 180;

    /// <summary>文件传输台账保留天数。</summary>
    public int TransferDays { get; set; } = 180;

    /// <summary>终端会话与录制文件保留天数。</summary>
    public int TerminalDays { get; set; } = 90;

    /// <summary>15s 原始遥测保留天数。</summary>
    public int RawSampleDays { get; set; } = 7;

    /// <summary>1min 聚合遥测保留天数。</summary>
    public int RollupDays { get; set; } = 90;

    /// <summary>已恢复告警事件保留天数；未恢复事件始终保留。</summary>
    public int AlertEventDays { get; set; } = 365;

    /// <summary>已结束的 Agent 更新任务保留天数；运行中任务始终保留。</summary>
    public int AgentUpdateJobDays { get; set; } = 90;

    /// <summary>清理任务间隔（分钟）。</summary>
    public int IntervalMinutes { get; set; } = 60;

    /// <summary>只记录待删除数量而不真正删除；默认执行，演示环境可显式开启。</summary>
    public bool DryRun { get; set; }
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
    string? Error,
    bool Truncated);

/// <summary>手动刷新只返回请求 ID，结果由代理随后上报并通过库存接口读取。</summary>
public sealed record ServerInventoryRefreshResponse(string RequestId);

public sealed record CreateServerCommandRequest(
    string Action,
    string Target,
    string? Reason,
    string? ParametersJson = null);

public sealed record ServerCommandDecisionRequest(string? Reason);

/// <summary>命令列表项；不返回 Output/Error，避免轮询载荷放大。</summary>
public sealed record ServerCommandSummaryResponse(
    Guid Id,
    Guid ServerId,
    Guid? TaskId,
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
    string? Reason);

public sealed record ServerCommandResponse(
    Guid Id,
    Guid ServerId,
    Guid? TaskId,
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
    string? Reason,
    string? ParametersJson);

public sealed record ServerCommandListResponse(
    IReadOnlyList<ServerCommandSummaryResponse> Items,
    string? NextCursor);

public sealed record ServerContainerLogsResponse(string ContainerId, int TailLines, string Text, bool Truncated = false);
