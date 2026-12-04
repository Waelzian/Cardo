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

public sealed record CertificateAlertSettingsInput(
    bool Enabled,
    IReadOnlyList<string>? Recipients);

public sealed record CertificateAlertSettingsView(
    bool Enabled,
    IReadOnlyList<string> Recipients);

public sealed record ControlSettingsResponse(
    string PlatformName,
    string? PublicBaseUrl,
    ControlSmtpSettingsView Smtp,
    CertificateAlertSettingsView CertificateAlerts,
    DateTimeOffset? InitializedAt);

public sealed record UpdateControlSettingsRequest(
    string PlatformName,
    string PublicBaseUrl,
    ControlSmtpSettingsInput? Smtp,
    CertificateAlertSettingsInput? CertificateAlerts);

public sealed record ControlTestEmailRequest(string To);

public sealed record ControlTestEmailResponse(bool Success, string? Error);
