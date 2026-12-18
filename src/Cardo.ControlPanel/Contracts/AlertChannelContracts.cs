namespace Cardo.ControlPanel.Contracts;

public sealed record AlertChannelView(
    Guid Id,
    string Name,
    string Kind,
    bool Enabled,
    string MinSeverity,
    bool NotifyOnResolved,
    string UrlHint,
    bool HasSecret,
    DateTimeOffset? LastTestedAt,
    bool? LastTestOk,
    string? LastTestError,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CreateAlertChannelRequest(
    string Name,
    string Kind,
    bool Enabled,
    string MinSeverity,
    bool NotifyOnResolved,
    string Url,
    string? Secret = null);

public sealed record UpdateAlertChannelRequest(
    string Name,
    string Kind,
    bool Enabled,
    string MinSeverity,
    bool NotifyOnResolved,
    string? Url = null,
    string? Secret = null,
    bool ClearSecret = false);

public sealed record TestAlertChannelResponse(
    bool Success,
    string? Error,
    DateTimeOffset TestedAt);
