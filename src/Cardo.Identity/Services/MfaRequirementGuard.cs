using Cardo.Platform;
using Cardo.Identity.Settings;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

/// <summary>
/// 用户级 MFA 要求的规范化与平台能力校验。
/// 只允许 null 或 true；false 在非 disabled 策略下拒绝，disabled 下等价 null。
/// </summary>
public sealed class MfaRequirementGuard(IdpSettingsStore settings)
{
    public async Task<bool?> NormalizeAsync(bool? mfaRequired, CancellationToken cancellationToken)
    {
        var mfa = (await settings.GetAsync(cancellationToken)).Security.Mfa;

        if (mfaRequired == false)
        {
            if (mfa.Policy != MfaPolicies.Disabled)
            {
                throw BusinessErrorException.Invalid(
                    "mfa_required_invalid",
                    "用户级 MFA 要求只能设为跟随策略或强制，不能显式关闭。");
            }

            return null;
        }

        if (mfaRequired == true && !MfaPolicy.CanSatisfyByEnrollment(mfa))
        {
            throw BusinessErrorException.Invalid(
                "mfa_unavailable",
                "平台当前没有可用的多因素认证绑定方式，不能要求该用户使用 MFA。");
        }

        return mfaRequired;
    }
}
