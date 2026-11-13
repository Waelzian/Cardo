namespace Mc609.Management.Contracts;

public sealed record ApiError(string Code, string Message);

public sealed record SetupStatusResponse(
    bool Initialized,
    bool DatabaseConnected,
    string? DatabaseVersion,
    string? ConnectionTarget,
    string PlatformName,
    string? PublicBaseUrl,
    string? Error);

public sealed record TestDatabaseResponse(bool Success, string? ServerVersion, string? Error);

public sealed record SmtpSettingsInput(
    bool Enabled,
    string? Host,
    int? Port,
    string? User,
    string? Password,
    string? From,
    bool UseStartTls);

public sealed record CompleteSetupRequest(
    string PlatformName,
    string PublicBaseUrl,
    string UserName,
    string? Email,
    string? DisplayName,
    string Password,
    SmtpSettingsInput? Smtp);

public sealed record CompleteSetupResponse(Guid UserId, string UserName, string DisplayName);

public sealed record LoginRequest(string UserName, string Password);

public sealed record MeResponse(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    bool IsPlatformAdmin);

public sealed record PlatformInfoResponse(
    string PlatformName,
    string Version,
    string? PublicBaseUrl,
    DateTimeOffset? InitializedAt,
    string? DatabaseVersion,
    int UserCount,
    DateTimeOffset ServerTime,
    long UptimeSeconds);

public sealed record SmtpSettingsView(
    bool Enabled,
    string? Host,
    int Port,
    string? User,
    bool HasPassword,
    string? From,
    bool UseStartTls);

public sealed record PlatformSettingsResponse(
    string PlatformName,
    string? PublicBaseUrl,
    SmtpSettingsView Smtp);

public sealed record UpdatePlatformSettingsRequest(
    string PlatformName,
    string PublicBaseUrl,
    SmtpSettingsInput? Smtp);

public sealed record TestEmailRequest(string To);

public sealed record SetupTestEmailRequest(SmtpSettingsInput Smtp, string To);

public sealed record TestEmailResponse(bool Success, string? Error);
