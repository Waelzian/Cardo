using Mc609.Management.Contracts;
using Mc609.Platform;

namespace Mc609.Management.Infrastructure;

public static class SecuritySettingsValidation
{
    public static Dictionary<string, string[]> Validate(
        UpdateSecuritySettingsRequest request,
        PlatformSettingsSnapshot current)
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
            && !request.MfaPasskeyEnabled)
        {
            errors["mfaPolicy"] = ["要求 MFA 时必须至少启用一种认证方式。"];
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
}
