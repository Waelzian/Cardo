namespace Mc609.Platform;

public static class PlatformSettingKeys
{
    public const string PlatformName = "platform.name";
    public const string PublicBaseUrl = "platform.public_base_url";
    public const string InitializedAt = "platform.initialized_at";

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
    public const string InvitationLifetimeHours = "invitation.lifetime_hours";

    public const string OidcAccessTokenLifetimeSeconds = "oidc.access_token_lifetime_seconds";
    public const string OidcIdTokenLifetimeSeconds = "oidc.id_token_lifetime_seconds";
    public const string OidcRefreshTokenLifetimeDays = "oidc.refresh_token_lifetime_days";
    public const string OidcAuthorizationCodeLifetimeSeconds = "oidc.authorization_code_lifetime_seconds";
    public const string OidcDeviceCodeLifetimeSeconds = "oidc.device_code_lifetime_seconds";
    public const string OidcDevicePollIntervalSeconds = "oidc.device_poll_interval_seconds";
}

public static class MfaPolicies
{
    public const string Disabled = "disabled";
    public const string Optional = "optional";
    public const string Required = "required";

    public static bool IsValid(string policy) => policy is Disabled or Optional or Required;
}

public sealed class SmtpSettings
{
    public bool Enabled { get; init; }

    public string? Host { get; init; }

    public int Port { get; init; } = 587;

    public string? User { get; init; }

    public string? Password { get; init; }

    public string? From { get; init; }

    public bool UseStartTls { get; init; } = true;
}

public sealed class RegistrationSettings
{
    public bool SelfRegistrationEnabled { get; init; }

    public TimeSpan EmailVerificationLifetime { get; init; } = TimeSpan.FromHours(24);
}

public sealed class PasswordPolicySettings
{
    public int MinLength { get; init; } = 10;

    public bool RequireLetter { get; init; } = true;

    public bool RequireDigit { get; init; } = true;

    /// <summary>用户自助修改密码后，是否结束该用户的其他会话。</summary>
    public bool RevokeOtherSessions { get; init; } = true;
}

public sealed class MfaSettings
{
    /// <summary>取值见 <see cref="MfaPolicies"/>。</summary>
    public string Policy { get; init; } = MfaPolicies.Optional;

    /// <summary>Passkey 登录是否计入多因素。false 时 Passkey 只算单因素。</summary>
    public bool PasskeySatisfiesMfa { get; init; } = true;

    public bool TotpEnabled { get; init; } = true;

    public bool PasskeyEnabled { get; init; } = true;
}

public sealed class LockoutSettings
{
    public int MaxAttempts { get; init; } = 5;

    public TimeSpan Duration { get; init; } = TimeSpan.FromMinutes(15);
}

public sealed class SessionSettings
{
    public TimeSpan Lifetime { get; init; } = TimeSpan.FromHours(8);

    public TimeSpan InvitationLifetime { get; init; } = TimeSpan.FromHours(72);
}

public sealed class SecuritySettings
{
    public RegistrationSettings Registration { get; init; } = new();

    public PasswordPolicySettings Password { get; init; } = new();

    public MfaSettings Mfa { get; init; } = new();

    public LockoutSettings Lockout { get; init; } = new();

    public SessionSettings Session { get; init; } = new();
}

public sealed class OidcSettings
{
    public const int MaxAccessTokenLifetimeSeconds = 3600;
    public const int MaxIdTokenLifetimeSeconds = 3600;
    public const int MaxRefreshTokenLifetimeDays = 365;
    public const int MaxAuthorizationCodeLifetimeSeconds = 600;
    public const int MaxDeviceCodeLifetimeSeconds = 1800;

    public int AccessTokenLifetimeSeconds { get; init; } = 900;

    public int IdTokenLifetimeSeconds { get; init; } = 600;

    public int RefreshTokenLifetimeDays { get; init; } = 30;

    public int AuthorizationCodeLifetimeSeconds { get; init; } = 60;

    public int DeviceCodeLifetimeSeconds { get; init; } = 600;

    public int DevicePollIntervalSeconds { get; init; } = 5;
}

public sealed class PlatformSettingsSnapshot
{
    public string PlatformName { get; init; } = "MC609";

    public string? PublicBaseUrl { get; init; }

    public bool IsInitialized { get; init; }

    public DateTimeOffset? InitializedAt { get; init; }

    public SmtpSettings Smtp { get; init; } = new();

    public SecuritySettings Security { get; init; } = new();

    public OidcSettings Oidc { get; init; } = new();
}
