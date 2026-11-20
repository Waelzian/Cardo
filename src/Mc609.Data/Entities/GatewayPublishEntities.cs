namespace Mc609.Data.Entities;

/// <summary>发布记录状态。</summary>
public static class GatewayPublishStatuses
{
    /// <summary>阶段 4 配置基线（运行时自动种子）。</summary>
    public const string Adopted = "adopted";

    /// <summary>已发布（含回滚产生的记录）。</summary>
    public const string Published = "published";

    /// <summary>发布被校验阻断，未产生快照。</summary>
    public const string Blocked = "blocked";

    public static readonly IReadOnlyList<string> All = [Adopted, Published, Blocked];

    public static bool IsValid(string value) => All.Contains(value);
}

/// <summary>发布记录来源。</summary>
public static class GatewayPublishSources
{
    /// <summary>运行时自动种子的阶段 4 基线。</summary>
    public const string Adopt = "adopt";

    /// <summary>常规发布。</summary>
    public const string Publish = "publish";

    /// <summary>指针回退式回滚。</summary>
    public const string Rollback = "rollback";

    public static readonly IReadOnlyList<string> All = [Adopt, Publish, Rollback];

    public static bool IsValid(string value) => All.Contains(value);
}

/// <summary>
/// 一次发布（含被阻断的尝试与回滚）的留痕。基线是发布/尝试当时的管理状态全量副本，
/// 是变更集差异计算的对照基准；差异在发布时冻结进 <see cref="DiffJson"/>。
/// </summary>
public sealed class GatewayPublishRecord
{
    public Guid Id { get; set; }

    /// <summary>取值见 <see cref="GatewayPublishStatuses"/>。</summary>
    public string Status { get; set; } = GatewayPublishStatuses.Published;

    /// <summary>取值见 <see cref="GatewayPublishSources"/>。</summary>
    public string Source { get; set; } = GatewayPublishSources.Publish;

    /// <summary>本记录对应的快照版本；blocked 为空。同一版本可出现在多条记录中（运行配置不变的发布）。</summary>
    public long? Version { get; set; }

    /// <summary>发布/回滚前的 pointer 版本。</summary>
    public long? PreviousVersion { get; set; }

    public Guid? SnapshotId { get; set; }

    /// <summary>管理状态全量副本（四张表全部可编辑字段）。</summary>
    public string BaselineJson { get; set; } = "{}";

    /// <summary>冻结的差异清单；回滚记录为 { type, fromVersion, toVersion }。</summary>
    public string DiffJson { get; set; } = "{}";

    /// <summary>blocked 记录的阻断清单。</summary>
    public string? ValidationJson { get; set; }

    public int ChangeCount { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>发布响应内确认生效的时间；超时后的最终生效不回填，以状态接口为准。</summary>
    public DateTimeOffset? AppliedAt { get; set; }
}
