using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// bearer 路由的策略派生：资源受众来自应用，方法 → Scope 来自路由。
/// 编译期将它写入 cardo-auth 配置；gateway.route_policies 仅保留为编辑态读模型。
/// </summary>
public static class RoutePolicyBuilder
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Empty =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> MethodScopes(GatewayRoute route)
    {
        if (route.Kind == RouteKinds.Stream || route.Protection != RouteProtections.Bearer)
        {
            return Empty;
        }

        var scopes = RouteModelJson.ParseMethodScopes(route.MethodScopes);

        // SEC-11：无方法级 Scope 的 bearer 路由显式写 *，与空映射/解析失败区分。
        return scopes.Count == 0
            ? new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["*"] = [],
            }
            : scopes;
    }
}
