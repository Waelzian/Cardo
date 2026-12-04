using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

/// <summary>单条路由的校验与编译：匹配、保护类型、方法级 Scope、分流与上游引用。</summary>
public static class RouteCompiler
{
    public static CompiledRoutePolicy? Compile(
        CompileContext context,
        GatewayRoute route,
        GatewayApplication application,
        GatewayUpstreamCluster upstream)
    {
        var routeId = route.Id.ToString();
        var stream = route.Kind == RouteKinds.Stream;

        if (!Validate(context, route, application, upstream))
        {
            return null;
        }

        var secrets = new List<CompiledSecret>();
        var dependencies = new List<ResourceDependency>
        {
            new(SnapshotResourceKinds.Upstream, upstream.Id.ToString()),
        };

        JsonObject plugins;

        try
        {
            plugins = PluginCompiler.BuildRoutePlugins(
                context,
                route,
                application,
                upstream,
                secrets,
                dependencies);
        }
        catch (Shared.Abstractions.BusinessErrorException ex)
        {
            context.Block("invalid_plugin", $"路由 {route.Name} 的插件配置无效：{ex.Message}", "route", routeId, route.Name);
            return null;
        }

        if (stream)
        {
            BuildStreamRoute(context, route, plugins, secrets, dependencies);
        }
        else
        {
            BuildHttpRoute(context, route, application, plugins, secrets, dependencies);
        }

        if (context.Blocking.Any(x => x.ResourceId == routeId))
        {
            return null;
        }

        context.EnsureUpstream(upstream);

        foreach (var dependency in dependencies
                     .Where(x => x.Kind == SnapshotResourceKinds.Upstream)
                     .DistinctBy(x => x.Id))
        {
            if (Guid.TryParse(dependency.Id, out var clusterId)
                && clusterId != upstream.Id
                && context.Clusters.TryGetValue(clusterId, out var splitCluster))
            {
                context.EnsureUpstream(splitCluster);
            }
        }

        var kind = stream ? SnapshotResourceKinds.StreamRoute : SnapshotResourceKinds.Route;

        // native 路由的认证在 APISIX 插件内完成，不进入边缘策略读模型。
        if (route.Protection == RouteProtections.Native)
        {
            return null;
        }

        var methodScopes = RoutePolicyBuilder.MethodScopes(route);

        return new CompiledRoutePolicy(
            routeId,
            route.Protection,
            route.Protection == RouteProtections.Bearer ? application.ResourceIdentifier : null,
            methodScopes);
    }

    private static bool Validate(
        CompileContext context,
        GatewayRoute route,
        GatewayApplication application,
        GatewayUpstreamCluster upstream)
    {
        var routeId = route.Id.ToString();

        if (!RouteKinds.IsValid(route.Kind))
        {
            context.Block("invalid_route_kind", $"路由 {route.Name} 的类型不合法。", "route", routeId, route.Name);
            return false;
        }

        if (!RouteProtections.IsValid(route.Protection))
        {
            context.Block("invalid_protection", $"路由 {route.Name} 的保护类型不合法。", "route", routeId, route.Name);
            return false;
        }

        if (route.Kind == RouteKinds.Stream)
        {
            return ValidateStream(context, route, upstream);
        }

        if (!RouteProtections.IsHttpRouteValid(route.Protection))
        {
            context.Block(
                "unsupported_protection",
                $"路由 {route.Name} 的保护类型 {route.Protection} 在 HTTP 路由中不受支持。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        var identityMode = context.Input.IdentityMode;

        if (route.Protection == RouteProtections.Native && !GatewayIdentityModes.AllowsNative(identityMode))
        {
            context.Block(
                "native_protection_unavailable",
                $"路由 {route.Name} 使用 native 保护，但当前身份模式为 {identityMode}。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (route.Protection is RouteProtections.Bearer or RouteProtections.ApiKey
            && !GatewayIdentityModes.UsesCardo(identityMode))
        {
            context.Block(
                "cardo_protection_unavailable",
                $"路由 {route.Name} 使用 {route.Protection} 保护，但当前身份模式为 {identityMode}。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (route.Protection == RouteProtections.Native
            && RouteModelJson.ParseMethodScopes(route.MethodScopes).Count > 0)
        {
            context.Block(
                "native_scopes_not_allowed",
                $"路由 {route.Name} 是 native 保护，不能配置 Cardo 方法级 Scope。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        try
        {
            var paths = RouteModelJson.ParsePaths(route.Paths);
            RouteExpression.CompilePaths(paths);
            RouteExpression.CompileConditions(
                RouteModelJson.ParseConditions(route.Vars),
                $"路由 {route.Name}");
        }
        catch (Shared.Abstractions.BusinessErrorException ex)
        {
            context.Block(ex.Code ?? "invalid_match", ex.Message, "route", routeId, route.Name);
            return false;
        }

        foreach (var address in route.RemoteAddrs)
        {
            try
            {
                RouteExpression.ValidateCidr(address, $"路由 {route.Name}");
            }
            catch (Shared.Abstractions.BusinessErrorException ex)
            {
                context.Block(ex.Code ?? "invalid_cidr", ex.Message, "route", routeId, route.Name);
                return false;
            }
        }

        if (route.Protection == RouteProtections.Bearer)
        {
            if (!ValidateBearer(context, route, application))
            {
                return false;
            }
        }
        else if (route.Protection == RouteProtections.ApiKey)
        {
            if (!ValidateApiKey(context, route))
            {
                return false;
            }
        }
        else if (RouteModelJson.ParseMethodScopes(route.MethodScopes).Count > 0)
        {
            context.Block(
                "scopes_not_allowed",
                $"路由 {route.Name} 不是 bearer 保护，不能配置方法级 Scope。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        try
        {
            ValidateTrafficSplit(context, route);
        }
        catch (Shared.Abstractions.BusinessErrorException ex)
        {
            context.Block(ex.Code ?? "invalid_traffic_split", ex.Message, "route", routeId, route.Name);
            return false;
        }

        UpstreamCompiler.ValidateForRoute(context, upstream, route);
        return !context.Blocking.Any(x => x.ResourceId == routeId);
    }

    private static bool ValidateBearer(
        CompileContext context,
        GatewayRoute route,
        GatewayApplication application)
    {
        var routeId = route.Id.ToString();

        if (application.ResourceIdentifier is null
            || !context.Input.Resources.TryGetValue(application.ResourceIdentifier, out var resource))
        {
            context.Block(
                "resource_required",
                $"路由 {route.Name} 是 bearer 路由，但应用未绑定有效资源。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (!resource.Enabled)
        {
            context.Block(
                "resource_disabled",
                $"路由 {route.Name} 绑定的资源已停用。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        var allowed = resource.Scopes.ToHashSet(StringComparer.Ordinal);
        var scopes = RouteModelJson.ParseMethodScopes(route.MethodScopes);

        foreach (var pair in scopes)
        {
            var invalid = pair.Value.FirstOrDefault(x => !allowed.Contains(x));

            if (invalid is not null)
            {
                context.Block(
                    "scope_not_in_resource",
                    $"路由 {route.Name} 的 Scope {invalid} 不属于资源 {resource.DisplayName}。",
                    "route",
                    routeId,
                    route.Name);
                return false;
            }
        }

        if (scopes.Count == 0)
        {
            return true;
        }

        if (route.Methods.Count == 0)
        {
            context.Block(
                "scopes_require_methods",
                $"路由 {route.Name} 配置了方法级 Scope，必须显式声明 methods。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        var declared = route.Methods.ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in scopes)
        {
            if (!declared.Contains(pair.Key))
            {
                context.Block(
                    "scope_method_undeclared",
                    $"路由 {route.Name} 的 Scope 方法 {pair.Key} 未在 methods 中声明。",
                    "route",
                    routeId,
                    route.Name);
                return false;
            }
        }

        foreach (var method in route.Methods.Where(x => x != "OPTIONS"))
        {
            var covered = scopes.ContainsKey(method)
                          || (method == "HEAD" && scopes.ContainsKey("GET"));

            if (!covered)
            {
                context.Block(
                    "scope_method_gap",
                    $"路由 {route.Name} 的方法 {method} 缺少 Scope 映射。",
                    "route",
                    routeId,
                    route.Name);
                return false;
            }
        }

        var auth = context.Input.CardoAuth;

        if (string.IsNullOrWhiteSpace(auth.ResolveUrl))
        {
            context.Block(
                "missing_resolve_url",
                "未配置 IdP resolve 地址（Gateway:CardoAuth:ResolveUrl），无法发布 bearer 路由。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (string.IsNullOrWhiteSpace(auth.ServiceToken))
        {
            context.Block(
                "missing_cardo_auth_service_token",
                "未配置 IdP 内部服务令牌（Gateway:CardoAuth:ServiceToken），无法发布 bearer 路由。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (string.IsNullOrWhiteSpace(auth.Redis.Host))
        {
            context.Block(
                "missing_cardo_auth_redis",
                "未配置 cardo-auth 的 Redis 地址，无法发布 bearer 路由。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        return true;
    }

    private static bool ValidateApiKey(CompileContext context, GatewayRoute route)
    {
        var routeId = route.Id.ToString();
        var bindings = context.BindingsByRoute.GetValueOrDefault(route.Id) ?? [];

        if (bindings.Count == 0)
        {
            context.Block(
                "consumer_binding_required",
                $"api_key 路由 {route.Name} 必须绑定消费者或消费者组。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        var hasConsumers = bindings.Any(x => x.ConsumerId is not null);
        var hasGroups = bindings.Any(x => x.ConsumerGroupId is not null);

        if (hasConsumers && hasGroups)
        {
            context.Block(
                "consumer_binding_mixed",
                $"api_key 路由 {route.Name} 不能同时绑定消费者与消费者组。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (hasConsumers)
        {
            foreach (var binding in bindings.Where(x => x.ConsumerId is not null))
            {
                if (!context.Consumers.TryGetValue(binding.ConsumerId!.Value, out var consumer)
                    || consumer.DeploymentId != route.DeploymentId
                    || !consumer.Enabled)
                {
                    context.Block(
                        "invalid_consumer_binding",
                        $"api_key 路由 {route.Name} 绑定了不可用的消费者。",
                        "route",
                        routeId,
                        route.Name);
                    return false;
                }
            }
        }

        foreach (var binding in bindings.Where(x => x.ConsumerGroupId is not null))
        {
            if (!context.Groups.TryGetValue(binding.ConsumerGroupId!.Value, out var group)
                || group.DeploymentId != route.DeploymentId
                || !group.Enabled)
            {
                context.Block(
                    "invalid_consumer_group_binding",
                    $"api_key 路由 {route.Name} 绑定了不可用的消费者组。",
                    "route",
                    routeId,
                    route.Name);
                return false;
            }
        }

        return true;
    }

    private static void ValidateTrafficSplit(CompileContext context, GatewayRoute route)
    {
        var split = RouteModelJson.ParseTrafficSplit(route.TrafficSplit);

        foreach (var rule in split.Rules)
        {
            if (rule.Conditions.Count == 0)
            {
                throw Shared.Abstractions.BusinessErrorException.Invalid(
                    "invalid_traffic_split",
                    $"路由 {route.Name} 的分流规则必须至少有一个条件。");
            }

            RouteExpression.CompileConditions(rule.Conditions, $"路由 {route.Name} 的分流规则");

            if (rule.Targets.Count == 0 || rule.Targets.Sum(x => x.Weight) <= 0)
            {
                throw Shared.Abstractions.BusinessErrorException.Invalid(
                    "invalid_traffic_split",
                    $"路由 {route.Name} 的分流规则权重之和必须大于 0。");
            }

            foreach (var target in rule.Targets)
            {
                if (target.Weight < 0)
                {
                    throw Shared.Abstractions.BusinessErrorException.Invalid(
                        "invalid_traffic_split",
                        $"路由 {route.Name} 的分流权重不能为负。");
                }

                if (!context.Clusters.TryGetValue(target.ClusterId, out var cluster)
                    || cluster.DeploymentId != route.DeploymentId)
                {
                    throw Shared.Abstractions.BusinessErrorException.Invalid(
                        "invalid_traffic_split",
                        $"路由 {route.Name} 的分流规则引用了其他部署或不存在的上游。");
                }
            }
        }
    }

    private static bool ValidateStream(
        CompileContext context,
        GatewayRoute route,
        GatewayUpstreamCluster upstream)
    {
        var routeId = route.Id.ToString();

        if (route.Protection != RouteProtections.Anonymous)
        {
            context.Block(
                "stream_protection",
                $"L4 路由 {route.Name} 只允许 anonymous（匿名访问）保护类型。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (route.ServerPort is null or < 1 or > 65535)
        {
            context.Block(
                "invalid_server_port",
                $"L4 路由 {route.Name} 必须填写 1 到 65535 的监听端口。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (RouteModelJson.ParseTrafficSplit(route.TrafficSplit).Rules.Count > 0)
        {
            context.Block(
                "stream_traffic_split_unsupported",
                $"L4 路由 {route.Name} 不能配置 traffic-split；APISIX 只在 HTTP 子系统实现该插件。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        if (RouteModelJson.ParsePaths(route.Paths).Count > 0
            || route.Hosts.Count > 0
            || route.Methods.Count > 0
            || RouteModelJson.ParseConditions(route.Vars).Count > 0)
        {
            context.Block(
                "stream_http_fields",
                $"L4 路由 {route.Name} 不能配置路径、Host、方法或 vars 条件。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        foreach (var value in new[] { route.ServerAddr, route.RemoteAddr }
                     .Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            try
            {
                RouteExpression.ValidateCidr(value!, $"L4 路由 {route.Name}");
            }
            catch (Shared.Abstractions.BusinessErrorException ex)
            {
                context.Block(ex.Code ?? "invalid_cidr", ex.Message, "route", routeId, route.Name);
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(route.Sni) && route.Snis.Count > 0)
        {
            context.Block(
                "stream_sni_both",
                $"L4 路由 {route.Name} 的 sni 与 snis 只能二选一。",
                "route",
                routeId,
                route.Name);
            return false;
        }

        try
        {
            ValidateTrafficSplit(context, route);
        }
        catch (Shared.Abstractions.BusinessErrorException ex)
        {
            context.Block(ex.Code ?? "invalid_traffic_split", ex.Message, "route", routeId, route.Name);
            return false;
        }

        UpstreamCompiler.ValidateForRoute(context, upstream, route);
        return !context.Blocking.Any(x => x.ResourceId == routeId);
    }

    private static void BuildHttpRoute(
        CompileContext context,
        GatewayRoute route,
        GatewayApplication application,
        JsonObject plugins,
        IReadOnlyList<CompiledSecret> secrets,
        IReadOnlyList<ResourceDependency> dependencies)
    {
        var paths = RouteModelJson.ParsePaths(route.Paths);
        var (uris, pathVars, _) = RouteExpression.CompilePaths(paths);
        var vars = new JsonArray();

        foreach (var condition in RouteExpression.CompileConditions(
                     RouteModelJson.ParseConditions(route.Vars),
                     $"路由 {route.Name}"))
        {
            vars.Add(condition?.DeepClone());
        }

        if (pathVars is not null)
        {
            foreach (var item in pathVars)
            {
                vars.Add(item?.DeepClone());
            }
        }

        var methods = route.Methods.ToList();

        if (plugins["cors"] is not null
            && methods.Count > 0
            && !methods.Contains("OPTIONS", StringComparer.OrdinalIgnoreCase))
        {
            methods.Add("OPTIONS");
        }

        var body = new JsonObject
        {
            ["id"] = route.Id.ToString(),
            ["name"] = route.Name,
            ["uris"] = uris,
            ["priority"] = route.Priority,
            ["upstream_id"] = route.UpstreamClusterId?.ToString(),
            ["status"] = 1,
            ["plugins"] = plugins,
            ["labels"] = CompileJson.Labels(GatewayLabels.ForRoute(
                route.DeploymentId,
                route.Id,
                application.Id)),
        };

        if (route.Description is { Length: > 0 })
        {
            body["desc"] = route.Description.Length <= 256 ? route.Description : route.Description[..256];
        }

        if (vars.Count > 0)
        {
            body["vars"] = vars;
        }

        if (route.Hosts.Count > 0)
        {
            body["hosts"] = CompileJson.Strings(route.Hosts);
        }

        if (methods.Count > 0)
        {
            body["methods"] = CompileJson.Strings(methods.Select(x => x.ToUpperInvariant()));
        }

        if (route.RemoteAddrs.Count > 0)
        {
            body["remote_addrs"] = CompileJson.Strings(route.RemoteAddrs);
        }

        if (route.EnableWebsocket)
        {
            body["enable_websocket"] = true;
        }

        context.Add(SnapshotResourceKinds.Route, route.Id.ToString(), body, secrets, dependencies);
    }

    private static void BuildStreamRoute(
        CompileContext context,
        GatewayRoute route,
        JsonObject plugins,
        IReadOnlyList<CompiledSecret> secrets,
        IReadOnlyList<ResourceDependency> dependencies)
    {
        var body = new JsonObject
        {
            ["id"] = route.Id.ToString(),
            ["name"] = route.Name,
            ["server_port"] = route.ServerPort,
            ["upstream_id"] = route.UpstreamClusterId?.ToString(),
            ["priority"] = route.Priority,
            ["plugins"] = plugins,
            ["labels"] = CompileJson.Labels(GatewayLabels.For(
                SnapshotResourceKinds.StreamRoute,
                route.DeploymentId,
                route.Id)),
        };

        if (route.Description is { Length: > 0 })
        {
            body["desc"] = route.Description.Length <= 256 ? route.Description : route.Description[..256];
        }

        if (!string.IsNullOrWhiteSpace(route.ServerAddr))
        {
            body["server_addr"] = route.ServerAddr;
        }

        if (!string.IsNullOrWhiteSpace(route.RemoteAddr))
        {
            body["remote_addr"] = route.RemoteAddr;
        }

        if (!string.IsNullOrWhiteSpace(route.Sni))
        {
            body["sni"] = route.Sni;
        }
        else if (route.Snis.Count > 0)
        {
            body["snis"] = CompileJson.Strings(route.Snis);
        }

        if (route.TlsPassthrough)
        {
            body["tls_passthrough"] = true;
        }

        context.Add(SnapshotResourceKinds.StreamRoute, route.Id.ToString(), body, secrets, dependencies);
    }
}
