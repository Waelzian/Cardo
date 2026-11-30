using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Models;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>路由保存期规则：kind、匹配、保护类型、方法级 Scope、分流、绑定与插件。</summary>
public static class RouteRules
{
    private static readonly string[] AllowedMethods =
        ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS", "TRACE", "CONNECT"];

    public static RouteValues Validate(
        RouteUpsertRequest request,
        GatewayApplication application,
        GatewayUpstreamCluster cluster,
        CatalogResource? resource,
        GatewayControl.Stores.PluginSchemaSet pluginSchemas,
        PluginPolicySnapshot policy,
        string identityMode)
    {
        var kind = string.IsNullOrWhiteSpace(request.Kind) ? RouteKinds.Http : request.Kind.Trim().ToLowerInvariant();

        if (!RouteKinds.IsValid(kind))
        {
            throw BusinessErrorException.Invalid("invalid_route_kind", "路由类型只能是 http 或 stream。");
        }

        var name = GatewayValidation.RequiredText(request.Name, 100, "路由名称");
        var protection = RouteProtections.Normalize(request.Protection);
        var paths = NormalizePaths(request.Paths);
        var vars = NormalizeConditions(request.Vars, "路由条件");
        var hosts = NormalizeHosts(request.Hosts);
        var methods = NormalizeMethods(request.Methods);
        var remoteAddrs = NormalizeCidrs(request.RemoteAddrs, "来源网段");
        var methodScopes = NormalizeMethodScopes(request.MethodScopes);
        var trafficSplit = NormalizeTrafficSplit(request.TrafficSplit);
        var binding = NormalizeBinding(request.ConsumerBinding);

        if (kind == RouteKinds.Stream)
        {
            ValidateStream(request, protection, paths, vars, hosts, methods, methodScopes, trafficSplit, binding);
        }
        else
        {
            ValidateHttp(
                request,
                application,
                cluster,
                resource,
                protection,
                paths,
                vars,
                methods,
                methodScopes,
                identityMode);
        }

        var plugins = PluginValidator.ValidateAndNormalize(
            request.Plugins?.ToJsonString(),
            new PluginValidationContext(
                kind == RouteKinds.Stream ? PluginPositions.Stream : PluginPositions.Route,
                protection == RouteProtections.ApiKey,
                cluster.Scheme,
                pluginSchemas.Select(kind == RouteKinds.Stream),
                policy,
                RouteAuthPlanes.Resolve(identityMode, protection)));

        var sni = request.Sni?.Trim().ToLowerInvariant();

        if (sni is not null && !GatewayValidation.IsCertificateHostname(sni))
        {
            throw BusinessErrorException.Invalid("invalid_sni", "L4 SNI 必须是合法主机名。");
        }

        return new RouteValues(
            kind,
            application.Id,
            name,
            GatewayValidation.OptionalText(request.Description, 500, "路由描述"),
            hosts,
            paths,
            vars,
            remoteAddrs,
            methods,
            methodScopes,
            request.Priority,
            request.EnableWebsocket,
            protection,
            request.UpstreamClusterId ?? cluster.Id,
            trafficSplit,
            kind == RouteKinds.Stream ? null : binding,
            request.ServerAddr?.Trim(),
            request.ServerPort,
            request.RemoteAddr?.Trim(),
            sni,
            NormalizeSnis(request.Snis),
            request.TlsPassthrough,
            plugins);
    }

    /// <summary>同一部署内 Host、路径、方法完全相同的启用路由阻断；正则路由 priority 必须唯一。</summary>
    public static void EnsureNoBlockingConflict(
        Guid? excludeRouteId,
        RouteValues values,
        IReadOnlyList<GatewayRoute> routes,
        bool selfEnabled = true)
    {
        if (!selfEnabled || values.Kind != RouteKinds.Http)
        {
            return;
        }

        var pathKey = PathKey(values.Paths);

        foreach (var other in routes.Where(x => x.Id != excludeRouteId
                                                && x.Enabled
                                                && x.Kind == RouteKinds.Http))
        {
            var otherPaths = RouteModelJson.ParsePaths(other.Paths);

            if (pathKey == PathKey(otherPaths)
                && values.Hosts.SetEquals(other.Hosts)
                && values.Methods.SetEquals(other.Methods))
            {
                throw BusinessErrorException.Conflict(
                    "route_conflict",
                    $"路由 {other.Name} 的 Host、路径与方法完全相同。");
            }
        }

        if (values.Paths.Any(x => RoutePathTypes.IsRegexLike(x.Type)))
        {
            var duplicate = routes.FirstOrDefault(x => x.Id != excludeRouteId
                                                       && x.Enabled
                                                       && x.Priority == values.Priority
                                                       && RouteModelJson.ParsePaths(x.Paths)
                                                           .Any(p => RoutePathTypes.IsRegexLike(p.Type)));

            if (duplicate is not null)
            {
                throw BusinessErrorException.Conflict(
                    "regex_priority_duplicate",
                    $"正则或参数化路由必须使用唯一 priority；{duplicate.Name} 已使用 {values.Priority}。");
            }
        }
    }

    public static IReadOnlyList<string> Warnings(
        RouteValues values,
        Guid? excludeRouteId,
        IReadOnlyList<GatewayRoute> routes)
    {
        var warnings = new List<string>();

        foreach (var other in routes.Where(x => x.Id != excludeRouteId
                                                && x.Enabled
                                                && x.Kind == values.Kind))
        {
            var otherPaths = RouteModelJson.ParsePaths(other.Paths);

            if (values.Kind == RouteKinds.Stream)
            {
                if (values.ServerPort == other.ServerPort
                    && string.Equals(values.ServerAddr, other.ServerAddr, StringComparison.Ordinal)
                    && SniKey(values.Sni, values.Snis) == SniKey(other.Sni, other.Snis))
                {
                    warnings.Add($"L4 路由 {other.Name} 使用相同的监听端口与 SNI 匹配。");
                }

                continue;
            }

            if (!MethodsIntersect(values.Methods, other.Methods)
                || !HostsIntersect(values.Hosts, other.Hosts))
            {
                continue;
            }

            var prefixes = values.Paths
                .Where(x => x.Type == RoutePathTypes.Prefix)
                .Select(x => x.Value)
                .ToList();
            var otherPrefixes = otherPaths
                .Where(x => x.Type == RoutePathTypes.Prefix)
                .Select(x => x.Value)
                .ToList();

            if (prefixes.Any(left => otherPrefixes.Any(right => PathsOverlap(left, right))))
            {
                warnings.Add($"前缀与路由 {other.Name} 重叠，实际匹配由 priority 决定。");
            }

            if (values.Hosts.Any(IsWildcard) || other.Hosts.Any(IsWildcard))
            {
                warnings.Add($"Host 通配与路由 {other.Name} 可能重叠。");
            }

            if (values.Paths.Any(x => RoutePathTypes.IsRegexLike(x.Type))
                && otherPaths.Any(x => RoutePathTypes.IsRegexLike(x.Type)))
            {
                warnings.Add($"路由 {other.Name} 同样使用 /* 正则匹配，实际匹配由 priority 决定。");
            }
        }

        return warnings.Distinct(StringComparer.Ordinal).ToList();
    }

    public static string SerializePlugins(JsonObject plugins) => plugins.ToJsonString();

    public static bool IsWildcard(string host) => host.StartsWith("*.", StringComparison.Ordinal);

    private static void ValidateHttp(
        RouteUpsertRequest request,
        GatewayApplication application,
        GatewayUpstreamCluster cluster,
        CatalogResource? resource,
        string protection,
        IReadOnlyList<RoutePathSpec> paths,
        IReadOnlyList<RouteConditionSpec> vars,
        HashSet<string> methods,
        IReadOnlyDictionary<string, IReadOnlyList<string>> methodScopes,
        string identityMode)
    {
        if (!RouteProtections.IsHttpRouteValid(protection) || protection == RouteProtections.Session)
        {
            throw BusinessErrorException.Invalid(
                "invalid_protection",
                "HTTP 路由的保护类型只能是 bearer、anonymous、api_key 或 native。");
        }

        if (protection == RouteProtections.Native && !GatewayIdentityModes.AllowsNative(identityMode))
        {
            throw BusinessErrorException.Invalid(
                "native_protection_unavailable",
                $"当前身份模式为 {identityMode}，native 保护类型只在 native 或 hybrid 模式下可用。");
        }

        if (protection is RouteProtections.Bearer or RouteProtections.ApiKey
            && !GatewayIdentityModes.UsesCardo(identityMode))
        {
            throw BusinessErrorException.Invalid(
                "cardo_protection_unavailable",
                $"当前身份模式为 {identityMode}，bearer/api_key 只在 cardo 或 hybrid 模式下可用。");
        }

        if (protection == RouteProtections.Native && methodScopes.Count > 0)
        {
            throw BusinessErrorException.Invalid(
                "native_scopes_not_allowed",
                "native 路由不使用 Cardo 方法级 Scope；请在 APISIX 原生认证插件中配置授权。");
        }

        if (protection == RouteProtections.Native && request.ConsumerBinding is not null)
        {
            throw BusinessErrorException.Invalid(
                "native_binding_not_allowed",
                "native 路由不使用 Cardo 消费者绑定；请在 APISIX 原生认证插件中配置凭据。");
        }

        if (paths.Count == 0)
        {
            throw BusinessErrorException.Invalid("invalid_path", "路由至少需要一个路径。");
        }

        try
        {
            RouteExpression.CompilePaths(paths);
            RouteExpression.CompileConditions(vars, "路由条件");
        }
        catch (BusinessErrorException)
        {
            throw;
        }

        ValidateUpstreamForRoute(cluster, RouteKinds.Http);

        if (protection == RouteProtections.Bearer)
        {
            if (application.ResourceIdentifier is null || resource is null)
            {
                throw BusinessErrorException.Invalid(
                    "resource_required",
                    $"应用 {application.Name} 未绑定业务资源，不能创建 bearer 路由。");
            }

            var allowed = resource.Scopes.ToHashSet(StringComparer.Ordinal);

            foreach (var pair in methodScopes)
            {
                var invalid = pair.Value.FirstOrDefault(x => !allowed.Contains(x));

                if (invalid is not null)
                {
                    throw BusinessErrorException.Invalid(
                        "scope_not_in_resource",
                        $"Scope {invalid} 不属于资源 {resource.DisplayName}。");
                }
            }

            if (methodScopes.Count > 0)
            {
                if (methods.Count == 0)
                {
                    throw BusinessErrorException.Invalid(
                        "scopes_require_methods",
                        "配置方法级 Scope 时必须显式声明 methods。");
                }

                foreach (var method in methodScopes.Keys.Where(x => !methods.Contains(x)))
                {
                    throw BusinessErrorException.Invalid(
                        "scope_method_undeclared",
                        $"Scope 方法 {method} 未在 methods 中声明。");
                }

                foreach (var method in methods.Where(x => x != "OPTIONS"))
                {
                    if (!methodScopes.ContainsKey(method)
                        && !(method == "HEAD" && methodScopes.ContainsKey("GET")))
                    {
                        throw BusinessErrorException.Invalid(
                            "scope_method_gap",
                            $"方法 {method} 缺少 Scope 映射。");
                    }
                }
            }
        }
        else if (methodScopes.Count > 0)
        {
            throw BusinessErrorException.Invalid(
                "scopes_not_allowed",
                "只有 bearer 路由可以配置方法级 Scope。");
        }

        if (protection == RouteProtections.ApiKey && request.ConsumerBinding is null)
        {
            throw BusinessErrorException.Invalid(
                "consumer_binding_required",
                "api_key 路由必须绑定消费者或消费者组。");
        }
    }

    private static void ValidateStream(
        RouteUpsertRequest request,
        string protection,
        IReadOnlyList<RoutePathSpec> paths,
        IReadOnlyList<RouteConditionSpec> vars,
        HashSet<string> hosts,
        HashSet<string> methods,
        IReadOnlyDictionary<string, IReadOnlyList<string>> methodScopes,
        TrafficSplitSpec trafficSplit,
        ConsumerBindingSpec? binding)
    {
        if (trafficSplit.Rules.Count > 0)
        {
            throw BusinessErrorException.Invalid(
                "stream_traffic_split_unsupported",
                "APISIX 的 traffic-split 只支持 HTTP，L4 路由不能配置分流规则。");
        }

        if (protection != RouteProtections.Anonymous)
        {
            throw BusinessErrorException.Invalid(
                "stream_protection",
                "L4 路由只允许 anonymous（匿名访问）保护类型。");
        }

        if (paths.Count > 0 || vars.Count > 0 || hosts.Count > 0 || methods.Count > 0)
        {
            throw BusinessErrorException.Invalid(
                "stream_http_fields",
                "L4 路由不能配置路径、Host、方法或 vars 条件。");
        }

        if (methodScopes.Count > 0 || binding is not null)
        {
            throw BusinessErrorException.Invalid(
                "stream_unsupported_fields",
                "L4 路由不支持方法级 Scope 或消费者绑定。");
        }

        if (request.EnableWebsocket)
        {
            throw BusinessErrorException.Invalid(
                "stream_unsupported_field",
                "L4 路由不支持 enable_websocket；该字段仅用于 HTTP 路由。");
        }

        if (request.ServerPort is null or < 1 or > 65535)
        {
            throw BusinessErrorException.Invalid("invalid_server_port", "L4 路由必须填写 1 到 65535 的监听端口。");
        }

        if (!string.IsNullOrWhiteSpace(request.Sni) && request.Snis is { Count: > 0 })
        {
            throw BusinessErrorException.Invalid("stream_sni_both", "sni 与 snis 只能二选一。");
        }
    }

    private static void ValidateUpstreamForRoute(GatewayUpstreamCluster cluster, string kind)
    {
        var valid = kind == RouteKinds.Stream
            ? UpstreamSchemes.IsStreamRouteScheme(cluster.Scheme)
            : UpstreamSchemes.IsHttpRouteScheme(cluster.Scheme);

        if (!valid)
        {
            throw BusinessErrorException.Invalid(
                "invalid_upstream_scheme",
                kind == RouteKinds.Stream
                    ? "L4 上游协议只能是 tcp、udp 或 tls。"
                    : "HTTP 路由的上游协议不兼容。");
        }
    }

    private static List<RoutePathSpec> NormalizePaths(IReadOnlyList<RoutePathRequest>? paths)
    {
        if (paths is null)
        {
            return [];
        }

        var result = new List<RoutePathSpec>();

        foreach (var item in paths)
        {
            var value = item.Value?.Trim() ?? string.Empty;
            var type = item.Type?.Trim().ToLowerInvariant() ?? RoutePathTypes.Prefix;

            if (!RoutePathTypes.IsValid(type))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_path_type",
                    "路径类型只能是 exact、prefix、regex 或 parameterized。");
            }

            result.Add(new RoutePathSpec(value, type));
        }

        return result
            .DistinctBy(x => $"{x.Type}:{x.Value}", StringComparer.Ordinal)
            .ToList();
    }

    private static List<RouteConditionSpec> NormalizeConditions(
        IReadOnlyList<RouteConditionRequest>? conditions,
        string context)
    {
        var result = new List<RouteConditionSpec>();

        foreach (var item in conditions ?? [])
        {
            var subject = item.Subject?.Trim() ?? string.Empty;
            var op = item.Operator?.Trim() ?? string.Empty;

            if (op is not ("==" or "~=" or "~~" or "~*" or "in" or "has" or "ipmatch"))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_var_operator",
                    $"{context} 的运算符 {op} 不受支持。");
            }

            var values = (item.Values ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToList();

            if (values.Count == 0)
            {
                throw BusinessErrorException.Invalid("invalid_var_value", $"{context} 的条件值不能为空。");
            }

            RouteExpression.MapSubject(subject);
            result.Add(new RouteConditionSpec(subject, op, values));
        }

        return result;
    }

    private static TrafficSplitSpec NormalizeTrafficSplit(TrafficSplitRequest? split)
    {
        if (split?.Rules is null || split.Rules.Count == 0)
        {
            return TrafficSplitSpec.Empty;
        }

        var rules = new List<TrafficSplitRuleSpec>();

        foreach (var rule in split.Rules)
        {
            var conditions = NormalizeConditions(rule.Conditions, "分流规则");
            var targets = (rule.Targets ?? [])
                .Select(x => new TrafficSplitTargetSpec(x.ClusterId, x.Weight))
                .ToList();

            if (conditions.Count == 0)
            {
                throw BusinessErrorException.Invalid("invalid_traffic_split", "分流规则必须至少有一个条件。");
            }

            if (targets.Count == 0 || targets.Sum(x => x.Weight) <= 0 || targets.Any(x => x.Weight < 0))
            {
                throw BusinessErrorException.Invalid("invalid_traffic_split", "分流权重之和必须大于 0，且不能为负。");
            }

            rules.Add(new TrafficSplitRuleSpec(conditions, targets));
        }

        return new TrafficSplitSpec(rules);
    }

    private static ConsumerBindingSpec? NormalizeBinding(ConsumerBindingRequest? binding)
    {
        if (binding is null || string.IsNullOrWhiteSpace(binding.Mode))
        {
            return null;
        }

        var mode = binding.Mode.Trim().ToLowerInvariant();

        if (mode == RouteBindingModes.Consumer)
        {
            var ids = (binding.ConsumerIds ?? [])
                .Where(x => x != Guid.Empty)
                .Distinct()
                .ToList();

            if (ids.Count == 0 || binding.ConsumerGroupId is not null)
            {
                throw BusinessErrorException.Invalid(
                    "invalid_consumer_binding",
                    "按消费者绑定时必须提供消费者 ID，且不能同时提供消费者组。");
            }

            return new ConsumerBindingSpec(mode, ids, null);
        }

        if (mode == RouteBindingModes.Group)
        {
            if (binding.ConsumerGroupId is null
                || binding.ConsumerIds is { Count: > 0 })
            {
                throw BusinessErrorException.Invalid(
                    "invalid_consumer_binding",
                    "按消费者组绑定时必须且只能提供消费者组 ID。");
            }

            return new ConsumerBindingSpec(mode, [], binding.ConsumerGroupId);
        }

        throw BusinessErrorException.Invalid("invalid_consumer_binding", "绑定模式只能是 consumer 或 group。");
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

    private static HashSet<string> NormalizeSnis(IReadOnlyList<string>? snis)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in snis ?? [])
        {
            var sni = item?.Trim().ToLowerInvariant() ?? string.Empty;

            if (!IsValidHost(sni))
            {
                throw BusinessErrorException.Invalid("invalid_sni", $"SNI {item} 不合法。");
            }

            result.Add(sni);
        }

        return result;
    }

    private static HashSet<string> NormalizeCidrs(IReadOnlyList<string>? values, string label)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in values ?? [])
        {
            var value = item?.Trim() ?? string.Empty;

            if (value.Length == 0)
            {
                continue;
            }

            RouteExpression.ValidateCidr(value, label);
            result.Add(value);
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

    private static Dictionary<string, IReadOnlyList<string>> NormalizeMethodScopes(
        IReadOnlyDictionary<string, IReadOnlyList<string>>? scopes)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in scopes ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            var method = pair.Key?.Trim().ToUpperInvariant() ?? string.Empty;

            if (!AllowedMethods.Contains(method, StringComparer.Ordinal))
            {
                throw BusinessErrorException.Invalid("invalid_method", $"Scope 方法 {pair.Key} 不合法。");
            }

            result[method] = (pair.Value ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        return result;
    }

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

public sealed record RouteValues(
    string Kind,
    Guid ApplicationId,
    string Name,
    string? Description,
    HashSet<string> Hosts,
    IReadOnlyList<RoutePathSpec> Paths,
    IReadOnlyList<RouteConditionSpec> Vars,
    HashSet<string> RemoteAddrs,
    HashSet<string> Methods,
    IReadOnlyDictionary<string, IReadOnlyList<string>> MethodScopes,
    int Priority,
    bool EnableWebsocket,
    string Protection,
    Guid UpstreamClusterId,
    TrafficSplitSpec TrafficSplit,
    ConsumerBindingSpec? ConsumerBinding,
    string? ServerAddr,
    int? ServerPort,
    string? RemoteAddr,
    string? Sni,
    HashSet<string> Snis,
    bool TlsPassthrough,
    JsonObject Plugins);
