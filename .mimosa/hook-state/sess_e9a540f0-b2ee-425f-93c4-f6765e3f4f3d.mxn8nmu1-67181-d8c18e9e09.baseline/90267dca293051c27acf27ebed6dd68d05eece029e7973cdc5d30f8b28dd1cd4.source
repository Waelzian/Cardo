namespace Cardo.Identity.Contracts;

public sealed record IdpSetupStatusResponse(
    bool Initialized,
    bool DatabaseConnected,
    string? DatabaseVersion,
    string? ConnectionTarget,
    string PlatformName,
    string Issuer,
    string? Error);

public sealed record TestDatabaseResponse(bool Success, string? ServerVersion, string? Error);

public sealed record IdpSetupCompleteRequest(
    string PlatformName,
    string UserName,
    string? Email,
    string? DisplayName,
    string Password,
    SmtpSettingsInput? Smtp,
    string PanelClientId,
    string PanelClientSecret,
    string PanelPublicBaseUrl);

public sealed record IdpSetupCompleteResponse(Guid UserId, string UserName, string DisplayName);

public sealed record SetupTestEmailRequest(SmtpSettingsInput Smtp, string To);
