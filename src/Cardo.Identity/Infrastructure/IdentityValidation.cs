using System.Net.Mail;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Platform;
using Cardo.Shared;

namespace Cardo.Identity.Infrastructure;

/// <summary>输入格式校验。业务规则（密码策略、唯一性、权限）不在这里。</summary>
public static class IdentityValidation
{
    public const int UserNameMinLength = 3;
    public const int UserNameMaxLength = CardoLimits.UserNameMaxLength;
    public const int DisplayNameMaxLength = CardoLimits.DisplayNameMaxLength;
    public const int GroupNameMaxLength = CardoLimits.GroupNameMaxLength;

    public static Dictionary<string, string[]> ValidateSetup(IdpSetupCompleteRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        Add(errors, "platformName", ValidatePlatformName(request.PlatformName));
        Add(errors, "userName", ValidateUserName(request.UserName));
        Add(errors, "email", ValidateOptionalEmail(request.Email));
        Add(errors, "password", PasswordPolicy.Validate(request.Password, new PasswordPolicySettings()));
        Add(errors, "panelClientId", ValidatePanelClientId(request.PanelClientId));
        Add(errors, "panelClientSecret", ValidatePanelClientSecret(request.PanelClientSecret));
        Add(errors, "panelPublicBaseUrl", ValidateIssuerUrl(request.PanelPublicBaseUrl));

        if (request.Smtp is { Enabled: true })
        {
            Add(errors, "smtp.host", ValidateSmtpInput(request.Smtp));
        }

        return errors;
    }

    private static string? ValidatePanelClientId(string? value)
    {
        var clientId = value?.Trim() ?? string.Empty;

        return clientId.Length is 0 or > 100
            ? "面板 OIDC 客户端 ID 不能为空且不能超过 100 个字符。"
            : null;
    }

    private static string? ValidatePanelClientSecret(string? value)
        => (value ?? string.Empty).Length < 16
            ? "面板 OIDC 客户端密钥不能少于 16 个字符。"
            : null;

    public static Dictionary<string, string[]> ValidateBrandingSettings(UpdateIdentityBrandingSettingsRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        Add(errors, "platformName", ValidatePlatformName(request.PlatformName));

        if (request.Smtp is { Enabled: true })
        {
            Add(errors, "smtp.host", ValidateSmtpInput(request.Smtp));
        }

        return errors;
    }

    public static string? ValidatePlatformName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "平台名称不能为空。";
        }

        return value.Trim().Length > CardoLimits.PlatformNameMaxLength
            ? $"平台名称不能超过 {CardoLimits.PlatformNameMaxLength} 个字符。"
            : null;
    }

    public static string? ValidateAbsoluteUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "平台访问地址不能为空。";
        }

        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            return "平台访问地址必须是完整的 URL。";
        }

        return uri.Scheme is "http" or "https" ? null : "平台访问地址必须以 http 或 https 开头。";
    }

    /// <summary>Issuer 必须是纯 origin，OIDC discovery 与 iss 都依赖这个约束。</summary>
    public static string? ValidateIssuerUrl(string? value)
    {
        var error = ValidateAbsoluteUrl(value);
        if (error is not null)
        {
            return error;
        }

        var uri = new Uri(value!.Trim(), UriKind.Absolute);
        if (uri.AbsolutePath is not ("" or "/")
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            return "平台访问地址必须是纯 origin，不能包含路径、查询或片段。";
        }

        return null;
    }

    public static string? ValidateUserName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "登录名不能为空。";
        }

        var trimmed = value.Trim();
        if (trimmed.Length is < UserNameMinLength or > UserNameMaxLength)
        {
            return $"登录名长度需在 {UserNameMinLength} 到 {UserNameMaxLength} 个字符之间。";
        }

        foreach (var ch in trimmed)
        {
            if (!char.IsLetterOrDigit(ch) && ch is not ('.' or '_' or '-'))
            {
                return "登录名只能包含字母、数字、点、下划线和连字符。";
            }
        }

        return null;
    }

    public static string? ValidateDisplayName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim().Length > DisplayNameMaxLength
            ? $"显示名称不能超过 {DisplayNameMaxLength} 个字符。"
            : null;
    }

    public static string? ValidateGroupName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "组名不能为空。";
        }

        var trimmed = value.Trim();
        if (trimmed.Length > GroupNameMaxLength)
        {
            return $"组名不能超过 {GroupNameMaxLength} 个字符。";
        }

        return trimmed.Contains('\n') || trimmed.Contains('\r') ? "组名不能包含换行。" : null;
    }

    public static string? ValidateOptionalEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > CardoLimits.EmailMaxLength)
        {
            return $"邮箱不能超过 {CardoLimits.EmailMaxLength} 个字符。";
        }

        return MailAddress.TryCreate(trimmed, out _) ? null : "邮箱格式不正确。";
    }

    public static string? ValidateRequiredEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "邮箱不能为空。";
        }

        return ValidateOptionalEmail(value);
    }

    public static string? ValidateSmtpInput(SmtpSettingsInput smtp)
    {
        if (string.IsNullOrWhiteSpace(smtp.Host))
        {
            return "启用邮件服务时必须填写 SMTP 服务器地址。";
        }

        if (smtp.Port is < 1 or > 65535)
        {
            return "SMTP 端口必须在 1 到 65535 之间。";
        }

        return string.IsNullOrWhiteSpace(smtp.From) ? "启用邮件服务时必须填写发件人地址。" : null;
    }

    public static void Add(Dictionary<string, string[]> errors, string field, string? error)
    {
        if (error is not null)
        {
            errors[field] = [error];
        }
    }
}
