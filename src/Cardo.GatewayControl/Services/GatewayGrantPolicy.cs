using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>物理网关授权边界校验（域名通配、路径前缀、L4/原生能力开关）。</summary>
public static class GatewayGrantPolicy
{
    public static List<string> NormalizeHostnames(IReadOnlyList<string>? input)
    {
        var items = (input ?? [])
            .Select(x => (x ?? string.Empty).Trim().ToLowerInvariant())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return items.Count == 0 ? ["*"] : items;
    }

    public static List<string> NormalizePathPrefixes(IReadOnlyList<string>? input)
        => (input ?? [])
            .Select(x => (x ?? string.Empty).Trim())
            .Where(x => x.Length > 0)
            .Select(x => x.StartsWith('/') ? x : "/" + x)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    public static bool IsHostnameAllowed(string hostname, IReadOnlyList<string> patterns)
    {
        var normalized = (hostname ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length == 0)
        {
            return false;
        }

        if (patterns.Any(p => p == "*"))
        {
            return true;
        }

        foreach (var pattern in patterns)
        {
            if (string.Equals(normalized, pattern, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (pattern.StartsWith("*.", StringComparison.Ordinal) && pattern.Length > 2)
            {
                var suffix = pattern[1..]; // ".example.com"
                if (normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
                    && normalized.Length > suffix.Length)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool IsPathAllowed(string path, IReadOnlyList<string> prefixes)
    {
        if (prefixes.Count == 0)
        {
            return true;
        }

        var normalized = (path ?? string.Empty).Trim();
        if (!normalized.StartsWith('/'))
        {
            normalized = "/" + normalized;
        }

        // 前缀/正则值尾部通配 * 只用于匹配判定，先剥离避免误判边界。
        var effective = normalized.TrimEnd('*');
        if (effective.Length == 0)
        {
            effective = "/";
        }

        foreach (var rawPrefix in prefixes)
        {
            var prefix = rawPrefix.TrimEnd('/');
            if (prefix.Length == 0)
            {
                return true;
            }

            if (string.Equals(effective, prefix, StringComparison.Ordinal)
                || effective.StartsWith(prefix + "/", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static void EnsureRouteAllowed(
        GatewayEnvironmentGrant grant,
        string kind,
        IReadOnlyCollection<string> hosts,
        IReadOnlyList<RoutePathSpec> paths)
    {
        if (kind == RouteKinds.Stream)
        {
            if (!grant.AllowStreamRoutes)
            {
                throw BusinessErrorException.Forbidden(
                    "gateway_grant_stream_denied",
                    "当前环境未被授权在此网关上创建 L4 Stream 路由。");
            }

            return;
        }

        var allowsWildcardAll = grant.AllowedHostnames.Contains("*", StringComparer.Ordinal);
        if (!allowsWildcardAll && hosts.Count == 0)
        {
            throw BusinessErrorException.Forbidden(
                "gateway_grant_hostname_required",
                "当前环境在共享网关上必须指定允许白名单内的 Host 域名。");
        }

        foreach (var host in hosts)
        {
            if (!IsHostnameAllowed(host, grant.AllowedHostnames))
            {
                throw BusinessErrorException.Forbidden(
                    "gateway_grant_hostname_denied",
                    $"域名 {host} 不在当前环境的网关授权白名单内。");
            }
        }

        if (grant.AllowedPathPrefixes.Count > 0)
        {
            foreach (var path in paths)
            {
                if (!IsPathAllowed(path.Value, grant.AllowedPathPrefixes))
                {
                    throw BusinessErrorException.Forbidden(
                        "gateway_grant_path_denied",
                        $"路径 {path.Value} 不在当前环境的网关授权前缀内。");
                }
            }
        }
    }

    public static void EnsureCertificateBindingAllowed(
        GatewayEnvironmentGrant grant,
        string usage,
        IReadOnlyList<string> snis)
    {
        if (usage != CertificateUsages.Server
            || grant.AllowedHostnames.Contains("*", StringComparer.Ordinal))
        {
            return;
        }

        foreach (var sni in snis)
        {
            if (!IsHostnameAllowed(sni, grant.AllowedHostnames))
            {
                throw BusinessErrorException.Forbidden(
                    "gateway_grant_hostname_denied",
                    $"SNI {sni} 不在当前环境的网关授权白名单内。");
            }
        }
    }
}
