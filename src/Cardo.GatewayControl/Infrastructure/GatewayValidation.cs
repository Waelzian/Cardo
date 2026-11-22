using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>网关管理面的通用输入校验。数据库约束负责兜底，这里给出可读错误。</summary>
public static class GatewayValidation
{
    public static string RequiredText(string? value, int maxLength, string field)
    {
        var text = value?.Trim() ?? string.Empty;

        if (text.Length == 0)
        {
            throw BusinessErrorException.Invalid("invalid_field", $"{field}不能为空。");
        }

        if (text.Length > maxLength)
        {
            throw BusinessErrorException.Invalid("invalid_field", $"{field}最长 {maxLength} 个字符。");
        }

        return text;
    }

    public static string? OptionalText(string? value, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        if (text.Length > maxLength)
        {
            throw BusinessErrorException.Invalid("invalid_field", $"{field}最长 {maxLength} 个字符。");
        }

        return text;
    }

    public static string NormalizeAdminUrl(string? value)
    {
        var text = RequiredText(value, 500, "Admin URL");

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw BusinessErrorException.Invalid(
                "invalid_admin_url",
                "Admin URL 必须是 http 或 https 绝对地址。");
        }

        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    public static string? NormalizeDataPlaneUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw BusinessErrorException.Invalid(
                "invalid_data_plane_url",
                "数据面地址必须是 http 或 https 绝对地址。");
        }

        return uri.GetLeftPart(UriPartial.Authority);
    }

    public static string RequiredKey(string? value, string field)
    {
        var text = value?.Trim() ?? string.Empty;

        if (text.Length is 0 or > 256)
        {
            throw BusinessErrorException.Invalid("invalid_credential", $"{field}长度需在 1 到 256 个字符之间。");
        }

        return text;
    }
}
