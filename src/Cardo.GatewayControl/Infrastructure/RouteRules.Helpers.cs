using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Models;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

public static partial class RouteRules
{
    private static bool IsValidHost(string host)
        => GatewayValidation.IsCertificateHostname(host);

    private static bool MethodsIntersect(ISet<string> left, IReadOnlyCollection<string> right)
        => left.Count == 0 || right.Count == 0 || left.Overlaps(right);

    private static bool HostsIntersect(ISet<string> left, IReadOnlyCollection<string> right)
    {
        if (left.Count == 0 || right.Count == 0)
        {
            return true;
        }

        return left.Any(a => right.Any(b => HostMatches(a, b)));
    }

    private static bool HostMatches(string left, string right)
    {
        if (left.Equals(right, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IsWildcard(left) && DomainMatchesWildcard(left[2..], right)
               || IsWildcard(right) && DomainMatchesWildcard(right[2..], left);
    }

    private static bool DomainMatchesWildcard(string suffix, string host)
        => host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase);

    private static bool PathsOverlap(string left, string right)
    {
        var a = left.TrimEnd('/');
        var b = right.TrimEnd('/');

        if (a.Length == 0 || b.Length == 0)
        {
            return true;
        }

        return a == b
               || a.StartsWith(b + "/", StringComparison.Ordinal)
               || b.StartsWith(a + "/", StringComparison.Ordinal);
    }

    private static string PathKey(IEnumerable<RoutePathSpec> paths)
        => string.Join('\n', paths
            .Select(x => $"{x.Type}:{x.Value}")
            .OrderBy(x => x, StringComparer.Ordinal));

    private static string SniKey(string? sni, IEnumerable<string> snis)
        => sni ?? string.Join(',', snis.OrderBy(x => x, StringComparer.Ordinal));
}
