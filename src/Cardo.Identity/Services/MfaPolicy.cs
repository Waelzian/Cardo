using Cardo.Data.Entities;
using Cardo.Identity.Stores;
using Cardo.Platform;

namespace Cardo.Identity.Services;

/// <summary>
/// 多因素认证判定。所有登录、会话与令牌路径共用同一套规则：
/// <c>disabled</c> 不要求；<c>required</c> 或用户显式要求即强制；
/// <c>optional</c> 下已绑定可用因子即必须验证。
/// </summary>
public static class MfaPolicy
{
    /// <summary>
    /// 当前账号是否必须完成第二因素。用户级 <see cref="User.MfaRequired"/> 为 true 时
    /// 即使策略为 optional 也强制；disabled 下用户级 true 休眠（不要求）。
    /// </summary>
    public static bool EffectiveRequired(User user, MfaSettings mfa, MfaAvailability availability)
        => EffectiveRequired(user.MfaRequired, mfa, availability);

    /// <summary>无实体版本，供统一会话判定使用同一规则。</summary>
    public static bool EffectiveRequired(bool? userMfaRequired, MfaSettings mfa, MfaAvailability availability)
        => mfa.Policy switch
        {
            MfaPolicies.Disabled => false,
            MfaPolicies.Required => true,
            _ => userMfaRequired == true || Satisfies(availability),
        };

    /// <summary>已绑定且平台启用、可作为 MFA 的因子。</summary>
    public static MfaAvailability CheckAvailability(bool hasTotp, bool hasMfaEligiblePasskey, MfaSettings settings)
        => new(
            HasTotp: hasTotp && settings.TotpEnabled,
            HasPasskey: hasMfaEligiblePasskey && settings.PasskeyEnabled,
            PasskeySatisfiesMfa: settings.PasskeySatisfiesMfa);

    /// <summary>账号当前是否已具备满足 MFA 的因子。</summary>
    public static bool Satisfies(MfaAvailability availability)
        => availability.HasTotp || (availability.HasPasskey && availability.PasskeySatisfiesMfa);

    /// <summary>会话的 AMR 是否满足当前 MFA 设置。恢复码视为一次有效的第二因素。</summary>
    public static bool SatisfiesSession(IReadOnlyList<string> amr, MfaSettings settings)
    {
        if (amr.Contains(AuthenticationMethodReferences.Recovery, StringComparer.Ordinal))
        {
            return true;
        }

        var hasTotp = settings.TotpEnabled
                      && amr.Contains(AuthenticationMethodReferences.Totp, StringComparer.Ordinal);
        var hasPasskey = settings.PasskeyEnabled
                         && settings.PasskeySatisfiesMfa
                         && amr.Contains(AuthenticationMethodReferences.Passkey, StringComparer.Ordinal);

        return hasTotp || hasPasskey;
    }

    /// <summary>
    /// 会话中真正可作为 MFA 强度的因子集合。PasskeySatisfiesMfa=false 时 Passkey 不计入，
    /// Host 敏感操作判定直接使用该集合，不再自行推断。
    /// </summary>
    public static IReadOnlyList<string> StrengthMethods(
        IReadOnlyList<string> amr,
        string? elevatedMethod,
        MfaSettings settings)
    {
        var candidates = new HashSet<string>(amr, StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(elevatedMethod))
        {
            candidates.Add(elevatedMethod);
        }

        var methods = new List<string>(3);
        if (candidates.Contains(AuthenticationMethodReferences.Totp) && settings.TotpEnabled)
        {
            methods.Add(AuthenticationMethodReferences.Totp);
        }

        if (candidates.Contains(AuthenticationMethodReferences.Passkey)
            && settings.PasskeyEnabled
            && settings.PasskeySatisfiesMfa)
        {
            methods.Add(AuthenticationMethodReferences.Passkey);
        }

        if (candidates.Contains(AuthenticationMethodReferences.Recovery))
        {
            methods.Add(AuthenticationMethodReferences.Recovery);
        }

        return methods;
    }

    /// <summary>当前已绑定的因子，用于账号安全页展示。</summary>
    public static IReadOnlyList<string> FactorMethods(MfaAvailability availability)
    {
        var methods = new List<string>(2);
        if (availability.HasTotp)
        {
            methods.Add("totp");
        }

        if (availability.HasPasskey && availability.PasskeySatisfiesMfa)
        {
            methods.Add("passkey");
        }

        return methods;
    }

    /// <summary>登录挑战可用的验证方式，包含仍有剩余的恢复码。</summary>
    public static IReadOnlyList<string> VerifyMethods(MfaAvailability availability, bool hasRecoveryCodes)
    {
        var methods = FactorMethods(availability).ToList();
        if (hasRecoveryCodes)
        {
            methods.Add("recovery");
        }

        return methods;
    }

    /// <summary>登录期是否至少存在一条能真正满足 MFA 的绑定路径。</summary>
    public static bool CanSatisfyByEnrollment(MfaSettings settings)
        => settings.TotpEnabled || (settings.PasskeyEnabled && settings.PasskeySatisfiesMfa);
}

public sealed record MfaAvailability(bool HasTotp, bool HasPasskey, bool PasskeySatisfiesMfa);
