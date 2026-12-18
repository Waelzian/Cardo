namespace Cardo.Platform.Notifications;

public sealed record AlertNotificationMessage(
    string EventKind,
    string Severity,
    string Title,
    string Summary,
    string SubjectType,
    string SubjectName,
    bool Resolved,
    DateTimeOffset StartedAt,
    DateTimeOffset? ResolvedAt,
    IReadOnlyDictionary<string, string>? Fields = null,
    object? Detail = null);

public sealed record AlertChannelDispatchResult(
    int Attempted,
    IReadOnlyList<string> Errors);

public sealed record AlertChannelSendResult(
    bool Success,
    string? Error = null);
