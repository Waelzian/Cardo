using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>路由保存期规则：路径、Host、方法、保护类型、Scope 与插件。</summary>
public static class RouteRules
{
    private static readonly string[] AllowedMethods =
        ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS", "TRACE", "CONNECT"];

    public static RouteValues Validate(
        RouteUpsertRequest request,
        GatewayApplication application,
        GatewayUpstreamCluster cluster,
        CatalogResource? resource)
    {
        var name = GatewayValidation.RequiredText(request.Name, 100, "路由名称");
        var path = ValidatePath(request.Path);

        if (!RoutePathTypes.IsValid(request.PathType))
        {
            throw BusinessErrorException.Invalid("invalid_path_type", "路径类型只能是 exact 或 prefix。");
        }

        var hosts = NormalizeHosts(request.Hosts);
        var methods = NormalizeMethods(request.Methods);
        var protection = request.Protection?.Trim().ToLowerInvariant() ?? string.Empty;

        if (protection == RouteProtections.Session)
        {
            throw BusinessErrorException.Invalid("unsupported_protection", "M2 不支持 session 保护类型。");
        }

        if (protection is not (RouteProtections.Bearer or RouteProtections.Public))
        {
            throw BusinessErrorException.Invalid("invalid_protection", "保护类型只能是 bearer 或 public。");
        }

        var scopes = NormalizeScopes(request.RequiredScopes);

        if (protection == RouteProtections.Bearer)
        {
            if (application.ResourceIdentifier is null || resource is null)
            {
                throw BusinessErrorException.Invalid(
                    "resource_required",
                    $"应用 {application.Name} 未绑定业务资源，不能创建 bearer 路由。");
            }

            var allowed = resource.Scopes.ToHashSet(StringComparer.Ordinal);
            var invalid = scopes.FirstOrDefault(x => !allowed.Contains(x));

            if (invalid is not null)
            {
                throw BusinessErrorException.Invalid(
                    "scope_not_in_resource",
                    $"Scope {invalid} 不属于资源 {resource.DisplayName}。");
            }

            if (scopes.Count > 0 && methods.Count != 1)
            {
                throw BusinessErrorException.Invalid(
                    "scope_method_conflict",
                    "带 Scope 的 bearer 路由只能匹配一个 HTTP 方法。");
            }
        }
        else
        {
            scopes.Clear();
        }

        var plugins = PluginValidator.ValidateAndNormalize(request.Plugins?.ToJsonString());

        return new RouteValues(
            name,
            GatewayValidation.OptionalText(request.Description, 500, "路由描述"),
            hosts,
            path,
            request.PathType,
            methods,
            request.Priority,
            protection,
            scopes,
            plugins,
            application.Id,
            cluster.Id);
    }

    /// <summary>同一部署内 Host、路径、方法完全相同的启用路由阻断。</summary>
    public static void EnsureNoBlockingConflict(
        Guid deploymentId,
        Guid? excludeRouteId,
        RouteValues values,
        IReadOnlyList<GatewayRoute> routes)
    {
        var conflict = routes.FirstOrDefault(x => x.Id != excludeRouteId
                                                 && x.Enabled
                                                 && values.Hosts.SetEquals(x.Hosts)
                                                 && values.Path == x.Path
                                                 && values.PathType == x.PathType
                                                 && values.Methods.SetEquals(x.Methods));

        if (conflict is not null)
        {
            throw BusinessErrorException.Conflict(
                "route_conflict",
                $"路由 {conflict.Name} 的 Host、路径与方法完全相同。");
        }
    }

    public static IReadOnlyList<string> Warnings(
        RouteValues values,
        Guid? excludeRouteId,
        IReadOnlyList<GatewayRoute> routes)
    {
        var warnings = new List<string>();

        foreach (var other in routes.Where(x => x.Id != excludeRouteId && x.Enabled))
        {
            if (!MethodsIntersect(values.Methods, other.Methods)
                || !HostsIntersect(values.Hosts, other.Hosts))
            {
                continue;
            }

            if (values.PathType == RoutePathTypes.Prefix
                && other.PathType == RoutePathTypes.Prefix
                && PathsOverlap(values.Path, other.Path))
            {
                warnings.Add($"前缀与路由 {other.Name} 重叠，实际匹配由 priority 决定。");
            }

            if (values.Hosts.Any(IsWildcard) || other.Hosts.Any(IsWildcard))
            {
                warnings.Add($"Host 通配与路由 {other.Name} 可能重叠。");
            }
        }

        return warnings.Distinct(StringComparer.Ordinal).ToList();
    }

    public static string SerializePlugins(JsonObject plugins) => plugins.ToJsonString();

    public static bool IsWildcard(string host) => host.StartsWith("*.", StringComparison.Ordinal);

    private static string ValidatePath(string? value)
    {
        var path = value?.Trim() ?? string.Empty;

        if (path.Length is 0 or > 500
            || !path.StartsWith('/')
            || path.Contains('?')
            || path.Contains('#')
            || path.Any(char.IsWhiteSpace)
            || path.Contains('*')
            || path.Contains('$'))
        {
            throw BusinessErrorException.Invalid(
                "invalid_path",
                "路径必须以 / 开头，最长 500 个字符，且不含查询串、片段、空白、* 与 $。");
        }

        return path;
    }

    private static HashSet<string> NormalizeHosts(IReadOnlyList<string>? hosts)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in hosts ?? [])
        {
            var host = item?.Trim().ToLowerInvariant() ?? string.Empty;

            if (!IsValidHost(host))
            {
                throw BusinessErrorException.Invalid("invalid_host", $"Host {item} 不合法。");
            }

            result.Add(host);
        }

        if (result.Count > 100)
        {
            throw BusinessErrorException.Invalid("too_many_hosts", "Host 最多 100 个。");
        }

        return result;
    }

    private static HashSet<string> NormalizeMethods(IReadOnlyList<string>? methods)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in methods ?? [])
        {
            var method = item?.Trim().ToUpperInvariant() ?? string.Empty;

            if (!AllowedMethods.Contains(method, StringComparer.Ordinal))
            {
                throw BusinessErrorException.Invalid("invalid_method", $"方法 {item} 不合法。");
            }

            result.Add(method);
        }

        return result;
    }

    private static List<string> NormalizeScopes(IReadOnlyList<string>? scopes)
        => (scopes ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static bool IsValidHost(string host)
    {
        if (host.Length is 0 or > 253)
        {
            return false;
        }

        var candidate = IsWildcard(host) ? host[2..] : host;

        return candidate.Length > 0
               && candidate.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '.')
               && !candidate.StartsWith('-')
               && !candidate.EndsWith('-');
    }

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
}

public sealed record RouteValues(
    string Name,
    string? Description,
    HashSet<string> Hosts,
    string Path,
    string PathType,
    HashSet<string> Methods,
    int Priority,
    string Protection,
    List<string> RequiredScopes,
    JsonObject Plugins,
    Guid ApplicationId,
    Guid UpstreamClusterId);
