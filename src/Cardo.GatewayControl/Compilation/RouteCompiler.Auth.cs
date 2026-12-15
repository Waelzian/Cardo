using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

public static partial class RouteCompiler
{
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
}
