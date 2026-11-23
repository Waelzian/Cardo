namespace Cardo.Identity.Contracts;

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

public sealed record CertificateAlertSettingsInput(
    bool Enabled,
    IReadOnlyList<string>? Recipients);

public sealed record CertificateAlertSettingsView(
    bool Enabled,
    IReadOnlyList<string> Recipients);

public sealed record PlatformSettingsResponse(
    string PlatformName,
    string? PublicBaseUrl,
    SmtpSettingsView Smtp,
    CertificateAlertSettingsView CertificateAlerts);

public sealed record UpdatePlatformSettingsRequest(
    string PlatformName,
    string PublicBaseUrl,
    SmtpSettingsInput? Smtp,
    CertificateAlertSettingsInput? CertificateAlerts = null);

public sealed record TestEmailRequest(string To);

public sealed record TestEmailResponse(bool Success, string? Error);

public sealed record SecuritySettingsResponse(
    bool SelfRegistrationEnabled,
    int PasswordMinLength,
    bool PasswordRequireLetter,
    bool PasswordRequireDigit,
    bool PasswordRevokeOtherSessions,
    string MfaPolicy,
    bool MfaPasskeySatisfies,
    bool MfaTotpEnabled,
    bool MfaPasskeyEnabled,
    int LockoutMaxAttempts,
    int LockoutDurationMinutes,
    int SessionLifetimeHours,
    int SessionAbsoluteLifetimeHours,
    int SessionAdminAbsoluteLifetimeHours,
    int SessionStepUpWindowMinutes,
    int InvitationLifetimeHours,
    int EmailVerificationLifetimeHours);

public sealed record UpdateSecuritySettingsRequest(
    bool SelfRegistrationEnabled,
    int PasswordMinLength,
    bool PasswordRequireLetter,
    bool PasswordRequireDigit,
    bool PasswordRevokeOtherSessions,
    string MfaPolicy,
    bool MfaPasskeySatisfies,
    bool MfaTotpEnabled,
    bool MfaPasskeyEnabled,
    int LockoutMaxAttempts,
    int LockoutDurationMinutes,
    int SessionLifetimeHours,
    int SessionAbsoluteLifetimeHours,
    int SessionAdminAbsoluteLifetimeHours,
    int SessionStepUpWindowMinutes,
    int InvitationLifetimeHours,
    int EmailVerificationLifetimeHours);

public sealed record OidcSettingsResponse(
    int AccessTokenLifetimeSeconds,
    int IdTokenLifetimeSeconds,
    int RefreshTokenLifetimeDays,
    int AuthorizationCodeLifetimeSeconds,
    int DeviceCodeLifetimeSeconds,
    int DevicePollIntervalSeconds,
    int InternalTokenLifetimeSeconds,
    int InternalTokenGroupsLimit,
    int MaxAccessTokenLifetimeSeconds,
    int MaxIdTokenLifetimeSeconds,
    int MaxRefreshTokenLifetimeDays);

public sealed record UpdateOidcSettingsRequest(
    int AccessTokenLifetimeSeconds,
    int IdTokenLifetimeSeconds,
    int RefreshTokenLifetimeDays,
    int AuthorizationCodeLifetimeSeconds,
    int DeviceCodeLifetimeSeconds,
    int DevicePollIntervalSeconds,
    int InternalTokenLifetimeSeconds,
    int InternalTokenGroupsLimit);
