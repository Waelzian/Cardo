using System.Text.RegularExpressions;
using Mc609.Data.Entities;
using Mc609.Shared.Abstractions;

namespace Mc609.Gateway.Services;

/// <summary>网关管理面的输入校验。业务规则（引用、唯一性）在服务层。</summary>
public static partial class GatewayValidation
{
    private static readonly HashSet<string> AllowedMethods = new(StringComparer.Ordinal)
    {
        "GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS", "TRACE", "CONNECT",
    };

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();

    public static string ValidateName(string? value, string field)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (!SlugPattern().IsMatch(trimmed))
        {
            throw Invalid($"{field}只能使用小写字母、数字和连字符，长度 1–64。");
        }

        return trimmed;
    }

    public static string ValidateDisplayName(string? value, string field)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length is < 1 or > 128)
        {
            throw Invalid($"{field}长度需在 1 到 128 个字符之间。");
        }

        return trimmed;
    }

    public static string? ValidateDescription(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length > 512
            ? throw Invalid("描述不能超过 512 个字符。")
            : trimmed;
    }

    public static string ValidateAddress(string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (trimmed.Length > 512
            || !Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw Invalid("目标地址必须是绝对 http/https URI，不含用户信息、查询或片段。");
        }

        return trimmed;
    }

    public static string? ValidateHost(string? value)
    {
        var trimmed = value?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > 253
            || trimmed.Contains('/')
            || trimmed.Contains('?')
            || trimmed.Contains('#')
            || trimmed.Contains('@')
            || trimmed.Contains(' '))
        {
            throw Invalid($"Host {trimmed} 格式不正确。");
        }

        if (trimmed.StartsWith("*.", StringComparison.Ordinal))
        {
            var host = trimmed[2..];
            if (host.Length == 0 || host.Contains('*'))
            {
                throw Invalid($"Host {trimmed} 格式不正确。");
            }

            return trimmed;
        }

        return trimmed.Contains('*') ? throw Invalid($"Host {trimmed} 格式不正确。") : trimmed;
    }

    public static IReadOnlyList<string> ValidateHosts(IEnumerable<string>? hosts)
    {
        var cleaned = (hosts ?? [])
            .Select(ValidateHost)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (cleaned.Count > 20)
        {
            throw Invalid("Host 最多 20 个。");
        }

        return cleaned;
    }

    public static string? ValidatePathPrefix(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > 512
            || !trimmed.StartsWith('/')
            || trimmed.EndsWith('/')
            || trimmed.Contains('{')
            || trimmed.Contains('}')
            || trimmed.Contains('?')
            || trimmed.Contains('#')
            || trimmed.Contains("//"))
        {
            throw Invalid("路径前缀必须以 / 开头且不以 / 结尾，不能包含 {}、?、# 或连续的 //。");
        }

        return trimmed;
    }

    public static string? ValidatePathPattern(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (trimmed.Length > 512
            || !trimmed.StartsWith('/')
            || trimmed.Contains('?')
            || trimmed.Contains('#')
            || trimmed.Contains("//"))
        {
            throw Invalid("路径模式必须以 / 开头，不能包含 ?、# 或连续的 //。");
        }

        return trimmed;
    }

    public static void ValidatePathCombination(string? prefix, string? pattern)
    {
        if (string.IsNullOrEmpty(prefix) || string.IsNullOrEmpty(pattern))
        {
            return;
        }

        if (!pattern.StartsWith(prefix, StringComparison.Ordinal)
            || pattern != prefix + "/{**catch-all}")
        {
            throw Invalid("路径模式必须是路径前缀加 /{**catch-all}。");
        }
    }

    public static IReadOnlyList<string> ValidateMethods(IEnumerable<string>? methods)
    {
        var cleaned = (methods ?? [])
            .Select(value => value.Trim().ToUpperInvariant())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToList();

        if (cleaned.Count > 10)
        {
            throw Invalid("方法最多 10 个。");
        }

        foreach (var method in cleaned.Where(method => !AllowedMethods.Contains(method)))
        {
            throw Invalid($"不支持的 HTTP 方法：{method}。");
        }

        return cleaned;
    }

    public static IReadOnlyList<string> ValidateScopes(IEnumerable<string>? scopes)
    {
        var cleaned = (scopes ?? [])
            .Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToList();

        if (cleaned.Count > 50)
        {
            throw Invalid("必需 Scope 最多 50 个。");
        }

        foreach (var scope in cleaned.Where(scope => scope.Length > 128))
        {
            throw Invalid($"Scope {scope} 超过 128 个字符。");
        }

        return cleaned;
    }

    public static void ValidateProtection(string protection)
    {
        if (!GatewayProtections.IsValid(protection))
        {
            throw Invalid("保护类型只能是 bearer、session 或 public。");
        }
    }

    public static int ValidateOrder(int order)
        => order is < -10000 or > 10000
            ? throw Invalid("路由顺序必须在 -10000 到 10000 之间。")
            : order;

    public static void ValidateMatch(IReadOnlyList<string> hosts, string? prefix, string? pattern)
    {
        if (hosts.Count == 0 && prefix is null && pattern is null)
        {
            throw Invalid("Host、路径前缀与路径模式至少填写一项。");
        }
    }

    private static BusinessErrorException Invalid(string message)
        => BusinessErrorException.Invalid("gateway_validation_failed", message);
}
