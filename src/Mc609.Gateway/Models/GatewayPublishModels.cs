using System.Text.Json;
using System.Text.Json.Serialization;
using Mc609.Data.Entities;
using Mc609.Gateway.Configuration;

namespace Mc609.Gateway.Models;

/// <summary>冻结进发布记录的差异载荷。</summary>
public sealed record GatewayDiffEnvelope(
    IReadOnlyList<GatewayChangeEntry> Changes,
    IReadOnlyList<GatewayAffectedEntry> Affected);

/// <summary>回滚记录的差异载荷。</summary>
public sealed record GatewayRollbackDiff(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("fromVersion")] long FromVersion,
    [property: JsonPropertyName("toVersion")] long ToVersion);

public static class GatewayDiffJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    public static string SerializeEnvelope(GatewayDiffEnvelope envelope)
        => JsonSerializer.Serialize(envelope, Options);

    public static string SerializeRollback(long fromVersion, long toVersion)
        => JsonSerializer.Serialize(new GatewayRollbackDiff("rollback", fromVersion, toVersion), Options);
}

/// <summary>变更集：草稿相对当前生效配置的派生差异。</summary>
public sealed record GatewayChangesetResult(
    long? BaselineVersion,
    long PointerVersion,
    bool HasBaseline,
    bool PayloadUnchanged,
    long? LastRollbackFromVersion,
    long? LastRollbackToVersion,
    IReadOnlyList<GatewayChangeEntry> Changes,
    IReadOnlyList<GatewayAffectedEntry> Affected,
    GatewayChangesetIssues Validation)
{
    public int ChangeCount => Changes.Count;
}

public sealed record GatewayChangeEntry(
    string Kind,
    Guid Id,
    string Name,
    string DisplayName,
    string Operation,
    IReadOnlyList<GatewayFieldChange> Fields,
    bool RuntimeImpact,
    string? RuntimeImpactReason);

public sealed record GatewayFieldChange(
    string Field,
    string Label,
    string? OldValue,
    string? NewValue);

public sealed record GatewayAffectedEntry(
    string Kind,
    Guid Id,
    string Name,
    string DisplayName,
    string ApplicationName,
    string Reason);

public sealed record GatewayChangesetIssues(
    IReadOnlyList<GatewayValidationIssue> Blocking,
    IReadOnlyList<GatewayValidationIssue> Warnings);

public sealed record GatewayValidationIssue(
    string Kind,
    Guid? Id,
    string? Name,
    string Message,
    string Hint);

/// <summary>发布/回滚动作的结果：记录摘要 + 运行面应用确认。</summary>
public sealed record GatewayPublishOutcome(
    GatewayPublishRecordSummary Record,
    GatewayApplyOutcome Apply);

public sealed record GatewayPublishRecordSummary(
    Guid Id,
    string Status,
    string Source,
    long? Version,
    long? PreviousVersion,
    int ChangeCount,
    string? Note,
    DateTimeOffset CreatedAt,
    string? CreatedByName,
    DateTimeOffset? AppliedAt,
    bool IsCurrent,
    string? DerivedStatus);

/// <summary>发布记录列表项：摘要 + 当前生效标记与派生状态。</summary>
public sealed record GatewayPublishRecordListItem(
    GatewayPublishRecordSummary Record,
    bool IsCurrent,
    string? DerivedStatus);

/// <summary>发布记录详情：记录 + 当前生效标记、派生状态与操作者显示名。</summary>
public sealed record GatewayPublishDetailResult(
    GatewayPublishRecord Record,
    bool IsCurrent,
    string? DerivedStatus,
    string? CreatedByName);
