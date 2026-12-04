using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Platform;

namespace Cardo.Identity.Services;

/// <summary>
/// 令牌路径的 MFA 复核：refresh_token 与 authorization_code 签发前，
/// 按当前策略与用户因子重新判断会话 AMR 是否仍然满足要求。
/// </summary>
public sealed class MfaSessionGuard(UserService users, IdpSettingsStore settingsStore)
{
    public async Task<bool> IsSatisfiedAsync(
        User user,
        IReadOnlyList<string> amr,
        CancellationToken cancellationToken)
    {
        var security = (await settingsStore.GetAsync(cancellationToken)).Security;

        var availability = MfaPolicy.CheckAvailability(
            await users.HasTotpAsync(user.Id, cancellationToken),
            await users.HasMfaEligiblePasskeyAsync(user.Id, cancellationToken),
            security.Mfa);

        return !MfaPolicy.EffectiveRequired(user, security.Mfa, availability)
               || MfaPolicy.SatisfiesSession(amr, security.Mfa);
    }
}
