using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

public static partial class RouteCompiler
{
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
}
