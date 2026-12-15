using System.Net;
using Cardo.Shared.Abstractions;

namespace Cardo.Certificates.Infrastructure;

/// <summary>证书中心自己的文本与主机名校验，不依赖网关模块。</summary>
public static class CertificateValidation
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
