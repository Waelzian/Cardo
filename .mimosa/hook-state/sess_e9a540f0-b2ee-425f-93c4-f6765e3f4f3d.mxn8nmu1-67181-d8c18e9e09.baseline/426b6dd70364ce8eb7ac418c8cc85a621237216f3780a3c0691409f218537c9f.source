using Cardo.Platform;
using Cardo.Shared;

namespace Cardo.Identity.Security;

/// <summary>密码规则。策略来自平台设置，所有设置密码的入口都必须走这里。</summary>
public static class PasswordPolicy
{
    public const int MaxLength = CardoLimits.PasswordMaxLength;

    public static string? Validate(string? password, PasswordPolicySettings settings)
    {
        if (string.IsNullOrEmpty(password))
        {
            return "密码不能为空。";
        }

        if (password.Length < settings.MinLength)
        {
            return $"密码至少需要 {settings.MinLength} 个字符。";
        }

        if (password.Length > MaxLength)
        {
            return $"密码不能超过 {MaxLength} 个字符。";
        }

        if (settings.RequireLetter && !password.Any(char.IsLetter))
        {
            return "密码需要包含字母。";
        }

        if (settings.RequireDigit && !password.Any(char.IsDigit))
        {
            return "密码需要包含数字。";
        }

        return null;
    }
}
