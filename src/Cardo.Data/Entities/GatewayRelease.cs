namespace Cardo.Data.Entities;

public static class ReleaseScopes
{
    /// <summary>全量发布：快照内所有资源。</summary>
    public const string Full = "full";

    /// <summary>系统发布：只 apply/验证证书。</summary>
    public const string Certificates = "certificates";

    /// <summary>系统发布：只同步凭据（过期/撤销）。</summary>
    public const string Credentials = "credentials";

    public static bool IsValid(string value) => value is Full or Certificates or Credentials;
}

public static class ReleaseStatuses
{
    public const string Queued = "queued";
    public const string Applying = "applying";
    public const string Converged = "converged";
    public const string RolledBack = "rolled_back";
    public const string Blocked = "blocked";
    public const string Inconsistent = "inconsistent";
    public const string Cancelled = "cancelled";

    public static bool IsValid(string value)
        => value is Queued or Applying or Converged or RolledBack or Blocked or Inconsistent or Cancelled;

    public static bool IsTerminal(string value)
        => value is Converged or RolledBack or Blocked or Inconsistent or Cancelled;
}

/// <summary>
/// 一次发布或回滚。异步执行：创建时为 queued，后台执行器抢占后进入 applying；
/// 每个部署同一时间只允许一个 queued/applying 发布。
/// </summary>
public sealed class GatewayRelease
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public Guid? SnapshotId { get; set; }

    /// <summary>快照版本；回滚复用目标版本；blocked 保留版本。</summary>
    public long? Version { get; set; }

    /// <summary>取值见 <see cref="ReleaseStatuses"/>。</summary>
    public string Status { get; set; } = ReleaseStatuses.Queued;

    /// <summary>取值见 <see cref="SnapshotSources"/>。</summary>
    public string Source { get; set; } = SnapshotSources.Publish;

    /// <summary>发布范围：全量 / 仅证书 / 仅凭据；系统发布不进入草稿差异。</summary>
    public string Scope { get; set; } = ReleaseScopes.Full;

    /// <summary>分区发布所属环境；为空表示平台全局发布。</summary>
    public Guid? ScopeEnvironmentId { get; set; }

    public Guid? TargetReleaseId { get; set; }

    /// <summary>发布前该部署最近一次收敛的发布。</summary>
    public Guid? PreviousReleaseId { get; set; }

    public int ChangeCount { get; set; }

    /// <summary>冻结的管理级差异。</summary>
    public string Diff { get; set; } = "{}";

    /// <summary>预检结果（含阻断项）。</summary>
    public string Validation { get; set; } = "{}";

    public string? Note { get; set; }

    public string? FailureSummary { get; set; }

    public string? ExecutorId { get; set; }

    public DateTimeOffset? HeartbeatAt { get; set; }

    /// <summary>人工请求取消的时间；执行器在资源步骤之间检查。</summary>
    public DateTimeOffset? CancelRequestedAt { get; set; }

    /// <summary>重试来源发布；重试复用原快照与范围。</summary>
    public Guid? RetryOf { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>发起人显示名快照；跨模块不读 identity schema。</summary>
    public string? CreatedByName { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public ConfigSnapshot? Snapshot { get; set; }

    public ICollection<ReleaseStep> Steps { get; set; } = [];
}
