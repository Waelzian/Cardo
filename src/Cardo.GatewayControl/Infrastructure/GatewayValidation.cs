using System.Net;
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

        // 密钥进入 HTTP 头；控制字符/换行可能导致头注入或被静默丢弃。
        if (text.Any(char.IsControl))
        {
            throw BusinessErrorException.Invalid("invalid_credential", $"{field}不能包含控制字符。");
        }

        return text;
    }

    /// <summary>主机名/IP 校验：允许纯 IP；主机名按 label 规则，禁止端口与冒号。</summary>
    public static bool IsHostname(string? value)
        => IsHostnameCore(value, allowWildcard: false);

    /// <summary>证书 SNI / ACME 域名校验：允许最左侧 <c>*.</c> 通配。</summary>
    public static bool IsCertificateHostname(string? value)
        => IsHostnameCore(value, allowWildcard: true);

    private static bool IsHostnameCore(string? value, bool allowWildcard)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var host = value.Trim();

        if (host.Length > 253)
        {
            return false;
        }

        if (host.StartsWith('[') && host.EndsWith(']'))
        {
            return IPAddress.TryParse(host[1..^1], out _);
        }

        if (IPAddress.TryParse(host, out _))
        {
            return true;
        }

        if (allowWildcard && host.StartsWith("*.", StringComparison.Ordinal))
        {
            host = host[2..];
        }
        else if (allowWildcard && host.Contains('*', StringComparison.Ordinal))
        {
            return false;
        }

        if (host.Length is 0 or > 253 || host.Contains(':'))
        {
            return false;
        }

        var labels = host.Split('.');

        return labels.All(label =>
            label.Length is > 0 and <= 63
            && label[0] != '-'
            && label[^1] != '-'
            && label.All(ch => char.IsLetterOrDigit(ch) || ch == '-'));
    }
}
