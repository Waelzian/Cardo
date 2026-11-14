namespace Mc609.Management.Contracts;

public sealed record SmtpSettingsInput(
    bool Enabled,
    string? Host,
    int? Port,
    string? User,
    string? Password,
    string? From,
    bool UseStartTls);

public sealed record SmtpSettingsView(
    bool Enabled,
    string? Host,
    int Port,
    string? User,
    bool HasPassword,
    string? From,
    bool UseStartTls);

public sealed record PlatformInfoResponse(
    string PlatformName,
    string Version,
    string? PublicBaseUrl,
    DateTimeOffset? InitializedAt,
    string? DatabaseVersion,
    int UserCount,
    DateTimeOffset ServerTime,
    long UptimeSeconds);

public sealed record PlatformSettingsResponse(
    string PlatformName,
    string? PublicBaseUrl,
    SmtpSettingsView Smtp);

public sealed record UpdatePlatformSettingsRequest(
    string PlatformName,
    string PublicBaseUrl,
    SmtpSettingsInput? Smtp);

public sealed record TestEmailRequest(string To);

public sealed record TestEmailResponse(bool Success, string? Error);
