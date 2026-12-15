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
}
