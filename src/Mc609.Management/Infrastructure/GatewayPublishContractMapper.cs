using System.Text.Json;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;
using Mc609.Management.Contracts;

namespace Mc609.Management.Infrastructure;

/// <summary>变更集与发布记录的契约映射。</summary>
public static class GatewayPublishContractMapper
{
    public static GatewayChangesetResponse ToResponse(GatewayChangesetResult result)
        => new(
            result.BaselineVersion,
            result.PointerVersion,
            result.HasBaseline,
            result.PayloadUnchanged,
            result.LastRollbackFromVersion?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            result.LastRollbackToVersion?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            result.Changes.Select(ToResponse).ToList(),
            result.Affected.Select(ToResponse).ToList(),
            ToResponse(result.Validation));

    public static GatewayChangeEntryResponse ToResponse(GatewayChangeEntry entry)
        => new(
            entry.Kind,
            entry.Id,
            entry.Name,
            entry.DisplayName,
            entry.Operation,
            entry.Fields.Select(ToResponse).ToList(),
            entry.RuntimeImpact,
            entry.RuntimeImpactReason);

    public static GatewayFieldChangeResponse ToResponse(GatewayFieldChange field)
        => new(field.Field, field.Label, field.OldValue, field.NewValue);

    public static GatewayAffectedEntryResponse ToResponse(GatewayAffectedEntry entry)
        => new(entry.Kind, entry.Id, entry.Name, entry.DisplayName, entry.ApplicationName, entry.Reason);

    public static GatewayChangesetValidationResponse ToResponse(GatewayChangesetIssues issues)
        => new(
            issues.Blocking.Select(ToResponse).ToList(),
            issues.Warnings.Select(ToResponse).ToList());

    public static GatewayValidationIssueResponse ToResponse(GatewayValidationIssue issue)
        => new(issue.Kind, issue.Id, issue.Name, issue.Message, issue.Hint);

    public static GatewayPublishResponse ToResponse(GatewayPublishOutcome outcome)
        => new(ToResponse(outcome.Record), ToResponse(outcome.Apply));

    public static GatewayPublishSummaryResponse ToResponse(GatewayPublishRecordSummary record)
        => new(
            record.Id,
            record.Status,
            record.Source,
            record.Version,
            record.PreviousVersion,
            record.ChangeCount,
            record.Note,
            record.CreatedAt,
            record.CreatedByName,
            record.AppliedAt,
            record.IsCurrent,
            record.DerivedStatus);

    public static GatewayPublishDetailResponse ToResponse(GatewayPublishDetailResult detail)
        => new(
            detail.Record.Id,
            detail.Record.Status,
            detail.Record.Source,
            detail.Record.Version,
            detail.Record.PreviousVersion,
            detail.Record.SnapshotId,
            detail.Record.ChangeCount,
            detail.Record.Note,
            detail.Record.CreatedAt,
            detail.CreatedByName,
            detail.Record.AppliedAt,
            detail.IsCurrent,
            detail.DerivedStatus,
            ParseJson(detail.Record.DiffJson),
            ParseValidation(detail.Record.ValidationJson),
            ParseJson(detail.Record.BaselineJson));

    public static GatewayApplyResponse ToResponse(GatewayApplyOutcome apply)
        => new(apply.Version, apply.Status, apply.AppliedAt, apply.Error);

    /// <summary>
    /// 发布记录的 validation 列存阻断项数组；详情契约统一为
    /// { blocking, warnings }，与变更集同形。历史/异常载荷原样返回。
    /// </summary>
    private static JsonElement? ParseValidation(string? json)
    {
        var parsed = ParseJson(json);
        if (parsed is null || parsed.Value.ValueKind != JsonValueKind.Array)
        {
            return parsed;
        }

        return JsonSerializer.SerializeToElement(new
        {
            blocking = parsed.Value.Clone(),
            warnings = Array.Empty<object>(),
        });
    }

    /// <summary>发布记录中的 jsonb 原文转 JsonElement；载荷损坏时返回 null，不抛 500。</summary>
    private static JsonElement? ParseJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<JsonElement>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
