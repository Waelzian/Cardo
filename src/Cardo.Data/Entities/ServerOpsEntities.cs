namespace Cardo.Data.Entities;

public static class ServerCommandStatuses
{
    /// <summary>命中审批策略，等待另一名管理员批准。</summary>
    public const string PendingApproval = "pending_approval";

    /// <summary>已批准或无需审批，等待下发/等待代理执行。</summary>
    public const string Queued = "queued";

    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string Rejected = "rejected";

    public static bool IsValid(string value) => value is
        PendingApproval or Queued or Running or Succeeded or Failed or Rejected;
}

public static class ServerTerminalStatuses
{
    public const string Open = "open";
    public const string Closed = "closed";
}

public static class ServerFileTransferDirections
{
    public const string Upload = "upload";
    public const string Download = "download";

    /// <summary>mkdir/rename/delete 等目录操作也进入统一账本。</summary>
    public const string Operation = "operation";
}

public static class ServerFileTransferStatuses
{
    public const string Pending = "pending";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
}

/// <summary>受控运维命令及其审批与执行终态；归 EF Core 唯一写入。</summary>
public sealed class ServerCommand
{
    public Guid Id { get; set; }

    /// <summary>批量任务 ID；单台命令为空。</summary>
    public Guid? TaskId { get; set; }

    public Guid ServerId { get; set; }

    /// <summary>白名单动作，如 <c>service.restart</c>。</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>服务名或容器 ID。</summary>
    public string Target { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="ServerCommandStatuses"/>。</summary>
    public string Status { get; set; } = ServerCommandStatuses.Queued;

    public bool ApprovalRequired { get; set; }

    public Guid? RequestedByUserId { get; set; }

    public string? RequestedByName { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid? ApprovedByUserId { get; set; }

    public string? ApprovedByName { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public int? ExitCode { get; set; }

    public string? Output { get; set; }

    public string? Error { get; set; }

    /// <summary>审批拒绝、只读拦截或代理离线等附加说明。</summary>
    public string? Reason { get; set; }

    /// <summary>客户端幂等键；同服务器内唯一，用于安全重试。</summary>
    public string? IdempotencyKey { get; set; }

    /// <summary>动作参数 JSON；仅 process.signal 等参数化动作使用，其余为空。</summary>
    public string? ParametersJson { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ServerNode? Server { get; set; }
}

/// <summary>Web 终端会话与录制元数据；录制文件本体按会话 ID 落盘。</summary>
public sealed class ServerTerminalSession
{
    public Guid Id { get; set; }

    public Guid ServerId { get; set; }

    public string Shell { get; set; } = string.Empty;

    /// <summary>非空表示容器内终端；值为容器 ID 或名称。</summary>
    public string? ContainerId { get; set; }

    /// <summary>容器内执行用户；空表示镜像默认用户。</summary>
    public string? ContainerUser { get; set; }

    /// <summary>取值见 <see cref="ServerTerminalStatuses"/>。</summary>
    public string Status { get; set; } = ServerTerminalStatuses.Open;

    public int Cols { get; set; }

    public int Rows { get; set; }

    public Guid? OpenedByUserId { get; set; }

    public string? OpenedByName { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public DateTimeOffset? EndedAt { get; set; }

    public long BytesRecorded { get; set; }

    public string? RecordingSha256 { get; set; }

    public string? LastError { get; set; }

    /// <summary>会话结束原因：client_closed / agent_closed / idle_timeout / socket_closed。</summary>
    public string? CloseReason { get; set; }

    public ServerNode? Server { get; set; }
}

/// <summary>受控文件上传/下载的传输记账。</summary>
public sealed class ServerFileTransfer
{
    public Guid Id { get; set; }

    public Guid ServerId { get; set; }

    /// <summary>取值见 <see cref="ServerFileTransferDirections"/>。</summary>
    public string Direction { get; set; } = ServerFileTransferDirections.Download;

    public string Path { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string? Sha256 { get; set; }

    /// <summary>取值见 <see cref="ServerFileTransferStatuses"/>。</summary>
    public string Status { get; set; } = ServerFileTransferStatuses.Pending;

    public Guid? RequestedByUserId { get; set; }

    public string? RequestedByName { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public string? Error { get; set; }

    public ServerNode? Server { get; set; }
}
