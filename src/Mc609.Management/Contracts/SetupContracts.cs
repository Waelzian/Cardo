namespace Mc609.Management.Contracts;

public sealed record SetupStatusResponse(
    bool Initialized,
    bool DatabaseConnected,
    string? DatabaseVersion,
    string? ConnectionTarget,
    string PlatformName,
    string? PublicBaseUrl,
    string? Error);

public sealed record TestDatabaseResponse(bool Success, string? ServerVersion, string? Error);

public sealed record CompleteSetupRequest(
    string PlatformName,
    string PublicBaseUrl,
    string UserName,
    string? Email,
    string? DisplayName,
    string Password,
    SmtpSettingsInput? Smtp);

public sealed record CompleteSetupResponse(Guid UserId, string UserName, string DisplayName);

public sealed record SetupTestEmailRequest(SmtpSettingsInput Smtp, string To);
