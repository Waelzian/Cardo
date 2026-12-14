namespace Cardo.ControlPanel.Contracts;

public sealed record ControlSmtpSettingsInput(
    bool Enabled,
    string? Host,
    int? Port,
    string? User,
    string? Password,
    string? From,
    bool UseStartTls);

public sealed record ControlSmtpSettingsView(
    bool Enabled,
    string? Host,
    int Port,
    string? User,
    bool HasPassword,
    string? From,
    bool UseStartTls);

public sealed record PlatformAlertSettingsInput(
    bool Enabled,
    IReadOnlyList<string>? Recipients,
    string? WebhookUrl);

public sealed record PlatformAlertSettingsView(
    bool Enabled,
    IReadOnlyList<string> Recipients,
    string? WebhookUrl);

public sealed record ControlSettingsResponse(
    string PlatformName,
    string? PublicBaseUrl,
    ControlSmtpSettingsView Smtp,
    PlatformAlertSettingsView PlatformAlerts,
    DateTimeOffset? InitializedAt);

public sealed record UpdateControlSettingsRequest(
    string PlatformName,
    string PublicBaseUrl,
    ControlSmtpSettingsInput? Smtp,
    PlatformAlertSettingsInput? PlatformAlerts = null);

public sealed record ControlTestEmailRequest(string To);

public sealed record ControlTestEmailResponse(bool Success, string? Error);
