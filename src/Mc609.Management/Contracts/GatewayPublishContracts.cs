using System.Text.Json;

namespace Mc609.Management.Contracts;

/// <summary>发布/回滚统一返回 record + apply；apply 只表示是否已通过 YARP 确认生效。</summary>
public sealed record GatewayPublishResponse(GatewayPublishSummaryResponse Record, GatewayApplyResponse Apply);

/// <summary>发布记录列表项。</summary>
public sealed record GatewayPublishSummaryResponse(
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

/// <summary>发布记录详情：冻结差异、校验结果与基线概览。</summary>
public sealed record GatewayPublishDetailResponse(
    Guid Id,
    string Status,
    string Source,
    long? Version,
    long? PreviousVersion,
    Guid? SnapshotId,
    int ChangeCount,
    string? Note,
    DateTimeOffset CreatedAt,
    string? CreatedByName,
    DateTimeOffset? AppliedAt,
    bool IsCurrent,
    string? DerivedStatus,
    JsonElement? Diff,
    JsonElement? Validation,
    JsonElement? Baseline);

/// <summary>变更集：草稿相对当前生效配置的派生差异与校验结果。</summary>
public sealed record GatewayChangesetResponse(
    long? BaselineVersion,
    long PointerVersion,
    bool HasBaseline,
    bool PayloadUnchanged,
    string? LastRollbackFromVersion,
    string? LastRollbackToVersion,
    IReadOnlyList<GatewayChangeEntryResponse> Changes,
    IReadOnlyList<GatewayAffectedEntryResponse> Affected,
    GatewayChangesetValidationResponse Validation);

public sealed record GatewayChangeEntryResponse(
    string Kind,
    Guid Id,
    string Name,
    string DisplayName,
    string Operation,
    IReadOnlyList<GatewayFieldChangeResponse> Fields,
    bool RuntimeImpact,
    string? RuntimeImpactReason);

public sealed record GatewayFieldChangeResponse(
    string Field,
    string? Label,
    string? OldValue,
    string? NewValue);

public sealed record GatewayAffectedEntryResponse(
    string Kind,
    Guid Id,
    string Name,
    string DisplayName,
    string ApplicationName,
    string Reason);

public sealed record GatewayChangesetValidationResponse(
    IReadOnlyList<GatewayValidationIssueResponse> Blocking,
    IReadOnlyList<GatewayValidationIssueResponse> Warnings);

public sealed record GatewayValidationIssueResponse(
    string Kind,
    Guid? Id,
    string? Name,
    string Message,
    string Hint);

public sealed record GatewayPublishRequest(string? Note);
