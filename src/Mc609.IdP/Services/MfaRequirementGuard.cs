using Mc609.Data;
using Mc609.Platform;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Services;

/// <summary>
/// 用户级 MFA 要求与全局 MFA 能力的一致性校验。
/// 避免出现“要求 MFA 但没有任何可用因子”的配置矛盾。
/// </summary>
public sealed class MfaRequirementGuard(PlatformSettingsStore settings, Mc609DbContext db)
{
    public async Task EnsureAssignableAsync(bool? mfaRequired, CancellationToken cancellationToken)
    {
        if (mfaRequired != true)
        {
            return;
        }

        var mfa = (await settings.GetAsync(cancellationToken)).Security.Mfa;

        if (!mfa.TotpEnabled && !mfa.PasskeyEnabled)
        {
            throw BusinessErrorException.Invalid(
                "mfa_unavailable",
                "平台未启用任何 MFA 方式，不能要求该用户使用 MFA。");
        }
    }

    public async Task EnsureFactorsRemainUsableAsync(
        bool totpEnabled,
        bool passkeyEnabled,
        CancellationToken cancellationToken)
    {
        if (totpEnabled || passkeyEnabled)
        {
            return;
        }

        if (await db.Users.AnyAsync(x => x.MfaRequired == true, cancellationToken))
        {
            throw BusinessErrorException.Invalid(
                "mfa_required_by_users",
                "仍有用户被要求使用 MFA，不能同时关闭 TOTP 与 Passkey。");
        }
    }
}
