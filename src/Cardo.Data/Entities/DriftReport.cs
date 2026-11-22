namespace Cardo.Data.Entities;

public static class DriftReportStatuses
{
    public const string Open = "open";
    public const string Resolved = "resolved";
}

public static class DriftItemTypes
{
    public const string Missing = "missing";
    public const string Modified = "modified";
    public const string Orphan = "orphan";
}

/// <summary>部署级漂移报告。每个部署最多一个 open 报告。</summary>
public sealed class DriftReport
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>期望值来源：部署的 target_release_id。</summary>
    public Guid? ReleaseId { get; set; }

    /// <summary>取值见 <see cref="DriftReportStatuses"/>。</summary>
    public string Status { get; set; } = DriftReportStatuses.Open;

    public DateTimeOffset DetectedAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public string? Summary { get; set; }

    /// <summary>items: kind/resource_id/type/expected_hash/observed_hash/modified_index。</summary>
    public string Items { get; set; } = "[]";
}
