namespace Cardo.Data.Entities;

public static class ServerTaskStatuses
{
    public const string PendingApproval = "pending_approval";
    public const string Running = "running";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string Rejected = "rejected";

    /// <summary>部分成功、部分失败或拒绝。</summary>
    public const string Partial = "partial";
}

/// <summary>
/// 批量命令任务头。每台目标服务器生成一条 <see cref="ServerCommand"/>，
/// 任务状态由子命令聚合得出，不单独落库。
/// </summary>
public sealed class ServerTask
{
    public Guid Id { get; set; }

    /// <summary>白名单动作，与 <see cref="ServerCommand.Action"/> 一致。</summary>
    public string Action { get; set; } = string.Empty;

    public string Target { get; set; } = string.Empty;

    /// <summary>目标选择方式的展示文本：servers / tag / environment。</summary>
    public string TargetMode { get; set; } = string.Empty;

    /// <summary>目标选择详情（服务器 ID 列表、标签或环境 ID）。</summary>
    public string TargetDetail { get; set; } = string.Empty;

    public string? Reason { get; set; }

    public Guid? RequestedByUserId { get; set; }

    public string? RequestedByName { get; set; }

    public string? IdempotencyKey { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ServerCommand> Commands { get; set; } = [];
}
