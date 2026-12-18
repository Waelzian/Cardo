using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

/// <summary>单条路由的校验与编译：匹配、保护类型、方法级 Scope、分流与上游引用。</summary>
public static partial class RouteCompiler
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
                application.Id,
                route.EnvironmentId)),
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
                route.Id,
                route.EnvironmentId)),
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
