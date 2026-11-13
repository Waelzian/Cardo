using System.Net.Mail;
using Mc609.Management.Contracts;

namespace Mc609.Management.Infrastructure;

public static class Validation
{
    private const int UserNameMinLength = 3;
    private const int UserNameMaxLength = 64;
    private const int PasswordMinLength = 10;

    public static Dictionary<string, string[]> ValidateSetup(CompleteSetupRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        Add(errors, "platformName", ValidatePlatformName(request.PlatformName));
        Add(errors, "publicBaseUrl", ValidateAbsoluteUrl(request.PublicBaseUrl));
        Add(errors, "userName", ValidateUserName(request.UserName));
        Add(errors, "email", ValidateOptionalEmail(request.Email));
        Add(errors, "password", ValidatePassword(request.Password));

        if (request.Smtp is { Enabled: true })
        {
            Add(errors, "smtp.host", ValidateSmtpInput(request.Smtp));
        }

        return errors;
    }

    public static Dictionary<string, string[]> ValidateSettings(UpdatePlatformSettingsRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        Add(errors, "platformName", ValidatePlatformName(request.PlatformName));
        Add(errors, "publicBaseUrl", ValidateAbsoluteUrl(request.PublicBaseUrl));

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

        return value.Trim().Length > 64 ? "平台名称不能超过 64 个字符。" : null;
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

    public static string? ValidateOptionalEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return MailAddress.TryCreate(value.Trim(), out _) ? null : "邮箱格式不正确。";
    }

    public static string? ValidatePassword(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "密码不能为空。";
        }

        if (value.Length < PasswordMinLength)
        {
            return $"密码至少需要 {PasswordMinLength} 个字符。";
        }

        if (!value.Any(char.IsLetter))
        {
            return "密码需要包含字母。";
        }

        return value.Any(char.IsDigit) ? null : "密码需要包含数字。";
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

    private static void Add(Dictionary<string, string[]> errors, string field, string? error)
    {
        if (error is not null)
        {
            errors[field] = [error];
        }
    }
}
