using Cardo.Platform;

namespace Cardo.Identity.Settings;

/// <summary>IdP 自有设置键。与平台设置同形但独立存放，IdP 运行时不读控制面库。</summary>
public static class IdpSettingKeys
{
    public const string PlatformName = "idp.platform_name";
    public const string InitializedAt = "idp.initialized_at";

    public const string SmtpEnabled = "smtp.enabled";
    public const string SmtpHost = "smtp.host";
    public const string SmtpPort = "smtp.port";
    public const string SmtpUser = "smtp.user";
    public const string SmtpPassword = "smtp.password";
    public const string SmtpFrom = "smtp.from";
    public const string SmtpUseStartTls = "smtp.use_start_tls";

    public const string SelfRegistrationEnabled = "registration.self_enabled";
    public const string EmailVerificationLifetimeHours = "registration.verification_lifetime_hours";

    public const string PasswordMinLength = "password.min_length";
    public const string PasswordRequireLetter = "password.require_letter";
    public const string PasswordRequireDigit = "password.require_digit";
    public const string PasswordRevokeOtherSessions = "password.revoke_other_sessions";

    public const string MfaPolicy = "mfa.policy";
    public const string MfaPasskeySatisfies = "mfa.passkey_satisfies";
    public const string MfaTotpEnabled = "mfa.totp_enabled";
    public const string MfaPasskeyEnabled = "mfa.passkey_enabled";

    public const string LockoutMaxAttempts = "lockout.max_attempts";
    public const string LockoutDurationMinutes = "lockout.duration_minutes";

    public const string SessionLifetimeHours = "session.lifetime_hours";
    public const string SessionAbsoluteLifetimeHours = "session.absolute_lifetime_hours";
    public const string SessionAdminAbsoluteLifetimeHours = "session.admin_absolute_lifetime_hours";
    public const string SessionStepUpWindowMinutes = "session.step_up_window_minutes";
    public const string InvitationLifetimeHours = "invitation.lifetime_hours";

    public const string OidcAccessTokenLifetimeSeconds = "oidc.access_token_lifetime_seconds";
    public const string OidcIdTokenLifetimeSeconds = "oidc.id_token_lifetime_seconds";
    public const string OidcRefreshTokenLifetimeDays = "oidc.refresh_token_lifetime_days";
    public const string OidcAuthorizationCodeLifetimeSeconds = "oidc.authorization_code_lifetime_seconds";
    public const string OidcDeviceCodeLifetimeSeconds = "oidc.device_code_lifetime_seconds";
    public const string OidcDevicePollIntervalSeconds = "oidc.device_poll_interval_seconds";
    public const string OidcInternalTokenLifetimeSeconds = "oidc.internal_token.lifetime_seconds";
    public const string OidcInternalTokenGroupsLimit = "oidc.internal_token.groups_limit";
}

public sealed class IdpSettingsSnapshot
{
    public string PlatformName { get; init; } = "CARDO";

    /// <summary>IdP 对外 origin；来自部署配置，不在运行时设置中修改。</summary>
    public string Issuer { get; init; } = string.Empty;

    public bool IsInitialized { get; init; }

    public DateTimeOffset? InitializedAt { get; init; }

    public SmtpSettings Smtp { get; init; } = new();

    public SecuritySettings Security { get; init; } = new();

    public OidcSettings Oidc { get; init; } = new();
}
