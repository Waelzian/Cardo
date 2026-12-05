using System.Globalization;

namespace Cardo.Platform;

/// <summary>
/// 把 platform_settings 的键值行转换成强类型的平台快照。
/// 所有数值在这里夹取到安全范围，避免脏数据让登录链路出现不可用配置。
/// </summary>
internal static class PlatformSettingsBuilder
{
    public static PlatformSettingsSnapshot Build(
        IReadOnlyDictionary<string, string> rows,
        Func<string?, string?> decryptSecret)
    {
        var initializedAtRaw = Get(rows, PlatformSettingKeys.InitializedAt);
        DateTimeOffset? initializedAt = DateTimeOffset.TryParse(
            initializedAtRaw,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed
            : null;

        var mfaPolicy = Get(rows, PlatformSettingKeys.MfaPolicy) ?? MfaPolicies.Optional;

        return new PlatformSettingsSnapshot
        {
            PlatformName = Get(rows, PlatformSettingKeys.PlatformName) ?? "CARDO",
            PublicBaseUrl = Get(rows, PlatformSettingKeys.PublicBaseUrl),
            IsInitialized = initializedAt is not null,
            InitializedAt = initializedAt,
            Smtp = new SmtpSettings
            {
                Enabled = ReadBool(rows, PlatformSettingKeys.SmtpEnabled, false),
                Host = Get(rows, PlatformSettingKeys.SmtpHost),
                Port = ReadInt(rows, PlatformSettingKeys.SmtpPort, 587, 1, 65535),
                User = Get(rows, PlatformSettingKeys.SmtpUser),
                Password = decryptSecret(Get(rows, PlatformSettingKeys.SmtpPassword)),
                From = Get(rows, PlatformSettingKeys.SmtpFrom),
                UseStartTls = ReadBool(rows, PlatformSettingKeys.SmtpUseStartTls, true),
            },
            PlatformAlerts = new PlatformAlertSettings
            {
                Enabled = ReadBool(rows, PlatformSettingKeys.PlatformAlertEnabled, false),
                Recipients = ParseList(Get(rows, PlatformSettingKeys.PlatformAlertRecipients)),
                WebhookUrl = Get(rows, PlatformSettingKeys.PlatformAlertWebhookUrl),
            },
            Security = new SecuritySettings
            {
                Registration = new RegistrationSettings
                {
                    SelfRegistrationEnabled = ReadBool(rows, PlatformSettingKeys.SelfRegistrationEnabled, false),
                    EmailVerificationLifetime = TimeSpan.FromHours(
                        ReadInt(rows, PlatformSettingKeys.EmailVerificationLifetimeHours, 24, 1, 168)),
                },
                Password = new PasswordPolicySettings
                {
                    MinLength = ReadInt(rows, PlatformSettingKeys.PasswordMinLength, 10, 8, 64),
                    RequireLetter = ReadBool(rows, PlatformSettingKeys.PasswordRequireLetter, true),
                    RequireDigit = ReadBool(rows, PlatformSettingKeys.PasswordRequireDigit, true),
                    RevokeOtherSessions = ReadBool(rows, PlatformSettingKeys.PasswordRevokeOtherSessions, true),
                },
                Mfa = new MfaSettings
                {
                    Policy = MfaPolicies.IsValid(mfaPolicy) ? mfaPolicy : MfaPolicies.Optional,
                    PasskeySatisfiesMfa = ReadBool(rows, PlatformSettingKeys.MfaPasskeySatisfies, true),
                    TotpEnabled = ReadBool(rows, PlatformSettingKeys.MfaTotpEnabled, true),
                    PasskeyEnabled = ReadBool(rows, PlatformSettingKeys.MfaPasskeyEnabled, true),
                },
                Lockout = new LockoutSettings
                {
                    MaxAttempts = ReadInt(rows, PlatformSettingKeys.LockoutMaxAttempts, 5, 3, 100),
                    Duration = TimeSpan.FromMinutes(
                        ReadInt(rows, PlatformSettingKeys.LockoutDurationMinutes, 15, 1, 1440)),
                },
                Session = new SessionSettings
                {
                    Lifetime = TimeSpan.FromHours(
                        ReadInt(rows, PlatformSettingKeys.SessionLifetimeHours, 8, 1, 720)),
                    AbsoluteLifetime = TimeSpan.FromHours(
                        ReadInt(rows, PlatformSettingKeys.SessionAbsoluteLifetimeHours, 168, 1, 720)),
                    AdminAbsoluteLifetime = TimeSpan.FromHours(
                        ReadInt(rows, PlatformSettingKeys.SessionAdminAbsoluteLifetimeHours, 24, 1, 168)),
                    StepUpWindow = TimeSpan.FromMinutes(
                        ReadInt(rows, PlatformSettingKeys.SessionStepUpWindowMinutes, 15, 1, 60)),
                    InvitationLifetime = TimeSpan.FromHours(
                        ReadInt(rows, PlatformSettingKeys.InvitationLifetimeHours, 72, 1, 720)),
                },
            },
            Oidc = new OidcSettings
            {
                AccessTokenLifetimeSeconds = ReadInt(
                    rows,
                    PlatformSettingKeys.OidcAccessTokenLifetimeSeconds,
                    900,
                    60,
                    OidcSettings.MaxAccessTokenLifetimeSeconds),
                IdTokenLifetimeSeconds = ReadInt(
                    rows,
                    PlatformSettingKeys.OidcIdTokenLifetimeSeconds,
                    600,
                    60,
                    OidcSettings.MaxIdTokenLifetimeSeconds),
                RefreshTokenLifetimeDays = ReadInt(
                    rows,
                    PlatformSettingKeys.OidcRefreshTokenLifetimeDays,
                    30,
                    1,
                    OidcSettings.MaxRefreshTokenLifetimeDays),
                AuthorizationCodeLifetimeSeconds = ReadInt(
                    rows,
                    PlatformSettingKeys.OidcAuthorizationCodeLifetimeSeconds,
                    60,
                    30,
                    OidcSettings.MaxAuthorizationCodeLifetimeSeconds),
                DeviceCodeLifetimeSeconds = ReadInt(
                    rows,
                    PlatformSettingKeys.OidcDeviceCodeLifetimeSeconds,
                    600,
                    60,
                    OidcSettings.MaxDeviceCodeLifetimeSeconds),
                DevicePollIntervalSeconds = ReadInt(
                    rows,
                    PlatformSettingKeys.OidcDevicePollIntervalSeconds,
                    5,
                    1,
                    60),
                InternalTokenLifetimeSeconds = ReadInt(
                    rows,
                    PlatformSettingKeys.OidcInternalTokenLifetimeSeconds,
                    60,
                    15,
                    300),
                InternalTokenGroupsLimit = ReadInt(
                    rows,
                    PlatformSettingKeys.OidcInternalTokenGroupsLimit,
                    150,
                    1,
                    500),
            },
        };
    }

    private static string? Get(IReadOnlyDictionary<string, string> rows, string key)
        => rows.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static bool ReadBool(IReadOnlyDictionary<string, string> rows, string key, bool fallback)
        => bool.TryParse(Get(rows, key), out var value) ? value : fallback;

    private static IReadOnlyList<string> ParseList(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : value
                .Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

    private static int ReadInt(IReadOnlyDictionary<string, string> rows, string key, int fallback, int min, int max)
    {
        if (!int.TryParse(Get(rows, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            return fallback;
        }

        return Math.Clamp(value, min, max);
    }
}
