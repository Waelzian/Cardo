namespace Cardo.Data.Entities;

public static class ReconcileRunStatuses
{
    public const string Running = "running";
    public const string Converged = "converged";
    public const string Failed = "failed";
    public const string Inconsistent = "inconsistent";
}

/// <summary>人工 reconcile 的运行记录。reconcile 不创建发布、不改草稿、不分配新版本。</summary>
public sealed class ReconcileRun
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>目标发布。</summary>
    public Guid? ReleaseId { get; set; }

    /// <summary>取值见 <see cref="ReconcileRunStatuses"/>。</summary>
    public string Status { get; set; } = ReconcileRunStatuses.Running;

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public string? ErrorSummary { get; set; }

    public string Steps { get; set; } = "[]";
}
