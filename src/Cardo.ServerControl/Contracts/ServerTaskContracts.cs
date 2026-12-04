namespace Cardo.ServerControl.Contracts;

/// <summary>批量任务目标：三选一，避免“手选 + 标签”语义含糊。</summary>
public sealed record ServerTaskTarget(
    IReadOnlyList<Guid>? ServerIds,
    string? Tag,
    Guid? EnvironmentId);

public sealed record CreateServerTaskRequest(
    string Action,
    string Target,
    string? Reason,
    ServerTaskTarget Selector);

/// <summary>任务头与聚合计数；状态由子命令推导。</summary>
public sealed record ServerTaskSummaryResponse(
    Guid Id,
    string Action,
    string Target,
    string TargetMode,
    string TargetDetail,
    string? Reason,
    Guid? RequestedByUserId,
    string? RequestedByName,
    DateTimeOffset CreatedAt,
    string Status,
    int Total,
    int PendingApproval,
    int Queued,
    int Running,
    int Succeeded,
    int Failed,
    int Rejected);

public sealed record ServerTaskItemResponse(
    Guid ServerId,
    string ServerName,
    Guid? CommandId,
    string Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    int? ExitCode,
    string? Reason);

public sealed record ServerTaskResponse(
    ServerTaskSummaryResponse Task,
    IReadOnlyList<ServerTaskItemResponse> Items);

public sealed record ServerTaskListResponse(
    IReadOnlyList<ServerTaskSummaryResponse> Items,
    string? NextCursor);
