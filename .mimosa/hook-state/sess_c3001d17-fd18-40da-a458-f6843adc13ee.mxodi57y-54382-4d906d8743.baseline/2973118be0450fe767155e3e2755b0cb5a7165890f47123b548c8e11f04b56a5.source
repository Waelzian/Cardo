using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>
/// 证书 SNI 与路由 Host 的覆盖判断。服务端证书按 SNI 隐式匹配接入规则，
/// 通配符只匹配子域，与路由 Host 的通配语义保持一致。
/// </summary>
public static class CertificateCoverage
{
    public static bool Covers(string pattern, string host)
    {
        var candidate = Normalize(pattern);
        var target = Normalize(host);

        if (candidate.Length == 0 || target.Length == 0)
        {
            return false;
        }

        if (candidate.Equals(target, StringComparison.Ordinal))
        {
            return true;
        }

        if (!candidate.StartsWith("*.", StringComparison.Ordinal))
        {
            return false;
        }

        var suffix = candidate[2..];
        return target.Length > suffix.Length + 1
               && target.EndsWith("." + suffix, StringComparison.Ordinal);
    }

    public static bool Intersects(string left, string right)
        => Covers(left, right) || Covers(right, left);

    public static IReadOnlyList<string> UncoveredHosts(
        IEnumerable<string> hosts,
        IEnumerable<string> serverSnis)
    {
        var snis = serverSnis.ToList();

        return hosts
            .Where(host => !snis.Any(sni => Covers(sni, host)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(host => host, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>接入规则保存与发布前检查使用的缺覆盖警告；只对带显式 Host 的 HTTP 路由生效。</summary>
    public static IReadOnlyList<string> Warnings(
        RouteValues values,
        IReadOnlyCollection<string> serverSnis)
    {
        if (values.Kind != RouteKinds.Http || values.Hosts.Count == 0)
        {
            return [];
        }

        var missing = UncoveredHosts(values.Hosts, serverSnis);

        return missing.Count == 0
            ? []
            : [$"接入规则 {values.Name} 的 Host {string.Join('、', missing)} 没有服务端证书覆盖。"];
    }

    private static string Normalize(string value)
        => value.Trim().TrimEnd('.').ToLowerInvariant();
}
