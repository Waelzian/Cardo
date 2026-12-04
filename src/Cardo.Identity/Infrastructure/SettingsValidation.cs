using Cardo.Identity.Contracts;
using Cardo.Identity.Settings;
using Cardo.Platform;

namespace Cardo.Identity.Infrastructure;

/// <summary>平台安全设置与 OIDC 设置的取值校验。</summary>
public static class SettingsValidation
{
    public static Dictionary<string, string[]> ValidateSecurity(
        UpdateSecuritySettingsRequest request,
        IdpSettingsSnapshot current)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.PasswordMinLength is < 10 or > 64)
        {
            errors["passwordMinLength"] = ["密码最小长度需在 10 到 64 之间。"];
        }

        if (!request.PasswordRequireLetter && !request.PasswordRequireDigit)
        {
            errors["passwordRequireLetter"] = ["字母与数字要求至少要保留一项。"];
        }

        if (!MfaPolicies.IsValid(request.MfaPolicy))
        {
            errors["mfaPolicy"] = ["MFA 策略取值不合法。"];
        }

        if (request.MfaPolicy == MfaPolicies.Required
            && !request.MfaTotpEnabled
            && !(request.MfaPasskeyEnabled && request.MfaPasskeySatisfies))
        {
            errors["mfaPolicy"] = ["要求 MFA 时至少需要一种能真正满足 MFA 的认证方式。"];
        }

        if (request.LockoutMaxAttempts is < 3 or > 100)
        {
            errors["lockoutMaxAttempts"] = ["失败次数阈值需在 3 到 100 之间。"];
        }

        if (request.LockoutDurationMinutes is < 1 or > 1440)
        {
            errors["lockoutDurationMinutes"] = ["锁定时长需在 1 到 1440 分钟之间。"];
        }

        if (request.SessionLifetimeHours is < 1 or > 720)
        {
            errors["sessionLifetimeHours"] = ["空闲超时需在 1 到 720 小时之间。"];
        }

        if (request.SessionAbsoluteLifetimeHours is < 1 or > 720)
        {
            errors["sessionAbsoluteLifetimeHours"] = ["会话绝对寿命需在 1 到 720 小时之间。"];
        }

        if (request.SessionAdminAbsoluteLifetimeHours is < 1 or > 168)
        {
            errors["sessionAdminAbsoluteLifetimeHours"] = ["管理员会话绝对寿命需在 1 到 168 小时之间。"];
        }

        if (request.SessionStepUpWindowMinutes is < 1 or > 60)
        {
            errors["sessionStepUpWindowMinutes"] = ["再认证豁免窗口需在 1 到 60 分钟之间。"];
        }

        if (request.InvitationLifetimeHours is < 1 or > 720)
        {
            errors["invitationLifetimeHours"] = ["邀请有效期需在 1 到 720 小时之间。"];
        }

        if (request.EmailVerificationLifetimeHours is < 1 or > 168)
        {
            errors["emailVerificationLifetimeHours"] = ["邮箱验证有效期需在 1 到 168 小时之间。"];
        }

        if (request.SelfRegistrationEnabled && !current.Smtp.Enabled)
        {
            errors["selfRegistrationEnabled"] = ["开启自助注册前必须先配置邮件服务，否则用户无法完成邮箱验证。"];
        }

        return errors;
    }

    public static Dictionary<string, string[]> ValidateOidc(UpdateOidcSettingsRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        Add(errors, "accessTokenLifetimeSeconds", request.AccessTokenLifetimeSeconds, 60, OidcSettings.MaxAccessTokenLifetimeSeconds);
        Add(errors, "idTokenLifetimeSeconds", request.IdTokenLifetimeSeconds, 60, OidcSettings.MaxIdTokenLifetimeSeconds);
        Add(errors, "refreshTokenLifetimeDays", request.RefreshTokenLifetimeDays, 1, OidcSettings.MaxRefreshTokenLifetimeDays);
        Add(errors, "authorizationCodeLifetimeSeconds", request.AuthorizationCodeLifetimeSeconds, 30, OidcSettings.MaxAuthorizationCodeLifetimeSeconds);
        Add(errors, "deviceCodeLifetimeSeconds", request.DeviceCodeLifetimeSeconds, 60, OidcSettings.MaxDeviceCodeLifetimeSeconds);
        Add(errors, "devicePollIntervalSeconds", request.DevicePollIntervalSeconds, 1, 60);
        Add(errors, "internalTokenLifetimeSeconds", request.InternalTokenLifetimeSeconds, 15, 300);
        Add(errors, "internalTokenGroupsLimit", request.InternalTokenGroupsLimit, 1, 500);

        return errors;
    }

    private static void Add(Dictionary<string, string[]> errors, string field, int value, int min, int max)
    {
        if (value < min || value > max)
        {
            errors[field] = [$"取值需在 {min} 到 {max} 之间。"];
        }
    }
}
