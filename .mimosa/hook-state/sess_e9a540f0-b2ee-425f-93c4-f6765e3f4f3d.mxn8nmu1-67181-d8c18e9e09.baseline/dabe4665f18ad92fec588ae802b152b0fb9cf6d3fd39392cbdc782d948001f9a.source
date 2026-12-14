namespace Cardo.ServerControl.Contracts;

public sealed record AlertRuleRequest(
    string Name,
    string Metric,
    string Comparator,
    double Threshold,
    int DurationSeconds,
    string ScopeMode,
    string? ScopeValue,
    bool EmailEnabled,
    string? EmailRecipients,
    bool WebhookEnabled,
    string? WebhookUrl,
    int SilenceMinutes,
    bool Enabled);

public sealed record AlertRuleResponse(
    Guid Id,
    string Name,
    string Metric,
    string Comparator,
    double Threshold,
    int DurationSeconds,
    string ScopeMode,
    string? ScopeValue,
    bool EmailEnabled,
    string? EmailRecipients,
    bool WebhookEnabled,
    string? WebhookUrl,
    int SilenceMinutes,
    bool Enabled,
    Guid? CreatedByUserId,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record AlertEventResponse(
    Guid Id,
    Guid RuleId,
    string RuleName,
    Guid ServerId,
    string ServerName,
    string Metric,
    string Comparator,
    double Threshold,
    double ObservedValue,
    string State,
    DateTimeOffset StartedAt,
    DateTimeOffset LastEvaluatedAt,
    DateTimeOffset? ResolvedAt,
    DateTimeOffset? LastNotifiedAt,
    string? NotifyError);

public sealed record AlertEventListResponse(
    IReadOnlyList<AlertEventResponse> Items,
    string? NextCursor);
