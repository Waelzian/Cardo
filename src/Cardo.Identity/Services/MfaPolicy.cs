using Cardo.Data.Entities;
using Cardo.Platform;

namespace Cardo.Identity.Services;

/// <summary>多因素认证策略判定。阶段 2 引入角色后在这里叠加角色维度。</summary>
public static class MfaPolicy
{
    public static bool IsRequired(User user, SecuritySettings security)
        => user.MfaRequired ?? security.Mfa.Policy == MfaPolicies.Required;

    public static MfaAvailability CheckAvailability(bool hasTotp, bool hasPasskey, MfaSettings settings)
        => new(
            HasTotp: hasTotp && settings.TotpEnabled,
            HasPasskey: hasPasskey && settings.PasskeyEnabled,
            PasskeySatisfiesMfa: settings.PasskeySatisfiesMfa);

    /// <summary>
    /// 当前账号是否已经具备满足 MFA 的因子。Passkey 只有配置为计入多因素时才算。
    /// </summary>
    public static bool Satisfies(MfaAvailability availability)
        => availability.HasTotp || (availability.HasPasskey && availability.PasskeySatisfiesMfa);

    /// <summary>可供用户选择或绑定的方式，用于登录页与账号安全页展示。</summary>
    public static IReadOnlyList<string> AllowedMethods(MfaAvailability availability)
    {
        var methods = new List<string>(2);
        if (availability.HasTotp)
        {
            methods.Add("totp");
        }

        if (availability.HasPasskey)
        {
            methods.Add("passkey");
        }

        return methods;
    }
}

public sealed record MfaAvailability(bool HasTotp, bool HasPasskey, bool PasskeySatisfiesMfa);
