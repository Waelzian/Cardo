using System.Globalization;
using Cardo.Platform;

namespace Cardo.Identity.Settings;

/// <summary>把 idp.settings 的键值行转换成强类型快照；数值统一夹取到安全范围。</summary>
internal static class IdpSettingsBuilder
{
    public static IdpSettingsSnapshot Build(
        IReadOnlyDictionary<string, string> rows,
        string issuer,
        Func<string?, string?> decryptSecret)
    {
        var initializedAtRaw = Get(rows, IdpSettingKeys.InitializedAt);
        DateTimeOffset? initializedAt = DateTimeOffset.TryParse(
            initializedAtRaw,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var parsed)
            ? parsed
            : null;

        var mfaPolicy = Get(rows, IdpSettingKeys.MfaPolicy) ?? MfaPolicies.Optional;

        return new IdpSettingsSnapshot
        {
            PlatformName = Get(rows, IdpSettingKeys.PlatformName) ?? "CARDO",
            Issuer = issuer,
            IsInitialized = initializedAt is not null,
            InitializedAt = initializedAt,
            Smtp = new SmtpSettings
            {
                Enabled = ReadBool(rows, IdpSettingKeys.SmtpEnabled, false),
                Host = Get(rows, IdpSettingKeys.SmtpHost),
                Port = ReadInt(rows, IdpSettingKeys.SmtpPort, 587, 1, 65535),
                User = Get(rows, IdpSettingKeys.SmtpUser),
                Password = decryptSecret(Get(rows, IdpSettingKeys.SmtpPassword)),
                From = Get(rows, IdpSettingKeys.SmtpFrom),
                UseStartTls = ReadBool(rows, IdpSettingKeys.SmtpUseStartTls, true),
            },
            Security = new SecuritySettings
            {
                Registration = new RegistrationSettings
                {
                    SelfRegistrationEnabled = ReadBool(rows, IdpSettingKeys.SelfRegistrationEnabled, false),
                    EmailVerificationLifetime = TimeSpan.FromHours(
                        ReadInt(rows, IdpSettingKeys.EmailVerificationLifetimeHours, 24, 1, 168)),
                },
                Password = new PasswordPolicySettings
                {
                    MinLength = ReadInt(rows, IdpSettingKeys.PasswordMinLength, 10, 8, 64),
                    RequireLetter = ReadBool(rows, IdpSettingKeys.PasswordRequireLetter, true),
                    RequireDigit = ReadBool(rows, IdpSettingKeys.PasswordRequireDigit, true),
                    RevokeOtherSessions = ReadBool(rows, IdpSettingKeys.PasswordRevokeOtherSessions, true),
                },
                Mfa = new MfaSettings
                {
                    Policy = MfaPolicies.IsValid(mfaPolicy) ? mfaPolicy : MfaPolicies.Optional,
                    PasskeySatisfiesMfa = ReadBool(rows, IdpSettingKeys.MfaPasskeySatisfies, true),
                    TotpEnabled = ReadBool(rows, IdpSettingKeys.MfaTotpEnabled, true),
                    PasskeyEnabled = ReadBool(rows, IdpSettingKeys.MfaPasskeyEnabled, true),
                },
                Lockout = new LockoutSettings
                {
                    MaxAttempts = ReadInt(rows, IdpSettingKeys.LockoutMaxAttempts, 5, 3, 100),
                    Duration = TimeSpan.FromMinutes(
                        ReadInt(rows, IdpSettingKeys.LockoutDurationMinutes, 15, 1, 1440)),
                },
                Session = new SessionSettings
                {
                    Lifetime = TimeSpan.FromHours(
                        ReadInt(rows, IdpSettingKeys.SessionLifetimeHours, 8, 1, 720)),
                    AbsoluteLifetime = TimeSpan.FromHours(
                        ReadInt(rows, IdpSettingKeys.SessionAbsoluteLifetimeHours, 168, 1, 720)),
                    AdminAbsoluteLifetime = TimeSpan.FromHours(
                        ReadInt(rows, IdpSettingKeys.SessionAdminAbsoluteLifetimeHours, 24, 1, 168)),
                    StepUpWindow = TimeSpan.FromMinutes(
                        ReadInt(rows, IdpSettingKeys.SessionStepUpWindowMinutes, 15, 1, 60)),
                    InvitationLifetime = TimeSpan.FromHours(
                        ReadInt(rows, IdpSettingKeys.InvitationLifetimeHours, 72, 1, 720)),
                },
            },
            Oidc = new OidcSettings
            {
                AccessTokenLifetimeSeconds = ReadInt(
                    rows,
                    IdpSettingKeys.OidcAccessTokenLifetimeSeconds,
                    900,
                    60,
                    OidcSettings.MaxAccessTokenLifetimeSeconds),
                IdTokenLifetimeSeconds = ReadInt(
                    rows,
                    IdpSettingKeys.OidcIdTokenLifetimeSeconds,
                    600,
                    60,
                    OidcSettings.MaxIdTokenLifetimeSeconds),
                RefreshTokenLifetimeDays = ReadInt(
                    rows,
                    IdpSettingKeys.OidcRefreshTokenLifetimeDays,
                    30,
                    1,
                    OidcSettings.MaxRefreshTokenLifetimeDays),
                AuthorizationCodeLifetimeSeconds = ReadInt(
                    rows,
                    IdpSettingKeys.OidcAuthorizationCodeLifetimeSeconds,
                    60,
                    30,
                    OidcSettings.MaxAuthorizationCodeLifetimeSeconds),
                DeviceCodeLifetimeSeconds = ReadInt(
                    rows,
                    IdpSettingKeys.OidcDeviceCodeLifetimeSeconds,
                    600,
                    60,
                    OidcSettings.MaxDeviceCodeLifetimeSeconds),
                DevicePollIntervalSeconds = ReadInt(
                    rows,
                    IdpSettingKeys.OidcDevicePollIntervalSeconds,
                    5,
                    1,
                    60),
                InternalTokenLifetimeSeconds = ReadInt(
                    rows,
                    IdpSettingKeys.OidcInternalTokenLifetimeSeconds,
                    60,
                    15,
                    300),
                InternalTokenGroupsLimit = ReadInt(
                    rows,
                    IdpSettingKeys.OidcInternalTokenGroupsLimit,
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

    private static int ReadInt(IReadOnlyDictionary<string, string> rows, string key, int fallback, int min, int max)
    {
        if (!int.TryParse(Get(rows, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            return fallback;
        }

        return Math.Clamp(value, min, max);
    }
}
