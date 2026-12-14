namespace Cardo.ControlPanel.Contracts;

public sealed record AuditEventResponse(
    long Id,
    DateTimeOffset OccurredAt,
    Guid? ActorId,
    string? ActorName,
    string Action,
    string? TargetType,
    string? TargetId,
    string? Detail,
    bool Truncated,
    string? IpAddress);

public sealed record AuditQueryResponse(
    IReadOnlyList<AuditEventResponse> Items,
    int Total);

/// <summary>审计查询条件；动作支持前缀匹配。</summary>
public sealed record AuditQuery(
    string? Action,
    Guid? ActorId,
    string? ActorName,
    string? TargetType,
    string? TargetId,
    DateTimeOffset? From,
    DateTimeOffset? To,
    int Page = 1,
    int PageSize = 25);
