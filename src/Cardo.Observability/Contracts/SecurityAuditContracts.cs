using System.Text.Json;

namespace Cardo.Observability.Contracts;

public static class SecurityAuditSources
{
    public const string Operations = "operations";
    public const string Identity = "identity";
    public const string Gateway = "gateway";

    public static readonly IReadOnlyList<string> All = [Operations, Identity, Gateway];

    public static bool IsValid(string value)
        => value is Operations or Identity or Gateway;
}

public static class SecurityAuditCoverage
{
    public const string Complete = "complete";
    public const string Sampled = "sampled";
    public const string Aggregate = "aggregate";
}

public static class SecurityAuditCategories
{
    public const string Change = "change";
    public const string Login = "login";
    public const string Auth = "auth";

    public static bool IsValid(string value) => value is Change or Login or Auth;
}

/// <summary>统一审计查询条件；三个源共享同一组参数，但各自维护游标。</summary>
public sealed record SecurityAuditQuery(
    string Source,
    DateTimeOffset From,
    DateTimeOffset To,
    string? Cursor,
    int Limit,
    string? Action = null,
    Guid? ActorId = null,
    string? Result = null,
    string? Category = null,
    string? GatewayId = null,
    string? RouteId = null,
    string? RequestId = null,
    int? Status = null,
    string? Reason = null);

public sealed record SecurityAuditActor(
    string Type,
    string? Id,
    string? Name);

public sealed record SecurityAuditTarget(
    string? Type,
    string? Id);

/// <summary>统一事件：源内字段映射到同一形状；源特有字段放 details。</summary>
public sealed record SecurityAuditEvent(
    string Id,
    DateTimeOffset OccurredAt,
    string Source,
    string Category,
    SecurityAuditActor Actor,
    string Action,
    SecurityAuditTarget Target,
    string Result,
    string? CorrelationId,
    string Coverage,
    JsonElement? Details);

public sealed record SecurityAuditPage(
    string Source,
    int SchemaVersion,
    IReadOnlyList<SecurityAuditEvent> Items,
    string? NextCursor,
    bool HasMore,
    string Coverage,
    int RetentionDays,
    IReadOnlyList<string> Warnings);

public sealed record SecurityAuditSourceStatus(
    string Source,
    bool Available,
    string Coverage,
    int RetentionDays,
    string? Error);

public sealed record SecurityAuditSourcesResponse(
    IReadOnlyList<SecurityAuditSourceStatus> Items);

/// <summary>网关日志适配器的原始行；由适配器映射成统一事件。</summary>
public sealed record GatewayLogQuery(
    DateTimeOffset From,
    DateTimeOffset To,
    string? Cursor,
    int Limit,
    string? Action,
    string? Result,
    string? GatewayId,
    string? RouteId,
    string? RequestId,
    int? Status,
    string? Reason,
    string? ActorId = null);
