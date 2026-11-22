using System.Globalization;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 把部署草稿编译为 APISIX upstream/route 与 route_policies。稳定 ID、受管标签、
/// 系统插件与规范化 hash 都在这层产生；不生成 service、plugin_config、consumer、ssl。
/// </summary>
public sealed class GatewayCompiler
{
    public CompiledGateway Compile(GatewayCompileInput input)
    {
        var blocking = new List<CompileIssue>();
        var warnings = new List<string>();

        var applications = input.Applications.ToDictionary(x => x.Id);
        var clusters = input.Clusters.ToDictionary(x => x.Id);
        var activeRoutes = input.Routes
            .Where(route => route.Enabled
                            && applications.TryGetValue(route.ApplicationId, out var app)
                            && app.Enabled)
            .ToList();

        DetectConflicts(activeRoutes, blocking);

        var upstreams = new Dictionary<Guid, CompiledResource>();
        var routes = new List<CompiledResource>();
        var policies = new List<CompiledRoutePolicy>();

        foreach (var route in activeRoutes)
        {
            var application = applications[route.ApplicationId];
            var resource = ResolveResource(application, input.Resources);
            var routeIssue = ValidateRoute(route, application, resource, clusters, input.AuthorizeUrl);

            if (routeIssue is not null)
            {
                blocking.Add(routeIssue);
                continue;
            }

            if (!clusters.TryGetValue(route.UpstreamClusterId, out var cluster)
                || cluster.Destinations.All(x => !x.Enabled))
            {
                blocking.Add(new CompileIssue(
                    "cluster_without_destination",
                    $"路由 {route.Name} 的上游集群没有启用的目标实例。",
                    "route",
                    route.Id.ToString(),
                    route.Name));
                continue;
            }

            if (!upstreams.ContainsKey(cluster.Id))
            {
                upstreams[cluster.Id] = BuildUpstream(cluster, input.DeploymentId);
            }

            var (plugins, pluginIssue) = BuildPlugins(route, input.AuthorizeUrl);
            if (pluginIssue is not null)
            {
                blocking.Add(new CompileIssue(
                    pluginIssue,
                    $"路由 {route.Name} 的插件配置无效。",
                    "route",
                    route.Id.ToString(),
                    route.Name));
                continue;
            }

            routes.Add(BuildRoute(route, application, plugins, input.DeploymentId));
            policies.Add(new CompiledRoutePolicy(
                route.Id.ToString(),
                route.Protection,
                route.Protection == RouteProtections.Bearer ? application.ResourceIdentifier : null,
                [.. route.RequiredScopes]));
        }

        foreach (var cluster in input.Clusters)
        {
            if (cluster.Destinations.All(x => !x.Enabled))
            {
                warnings.Add($"上游集群 {cluster.Name} 没有启用的目标实例，未生成运行配置。");
            }
        }

        var allResources = upstreams.Values
            .Concat(routes)
            .OrderBy(x => x.Kind, StringComparer.Ordinal)
            .ThenBy(x => x.ResourceId, StringComparer.Ordinal)
            .ToList();

        var hash = ComputeHash(allResources);
        var baseline = GatewayBaseline.Build(input.Applications, input.Routes, input.Clusters);

        return new CompiledGateway(
            upstreams.Values.OrderBy(x => x.ResourceId, StringComparer.Ordinal).ToList(),
            routes.OrderBy(x => x.ResourceId, StringComparer.Ordinal).ToList(),
            policies,
            baseline,
            hash,
            blocking,
            warnings.Distinct(StringComparer.Ordinal).ToList());
    }

    private static CompileIssue? ValidateRoute(
        GatewayRoute route,
        GatewayApplication application,
        CatalogResource? resource,
        IReadOnlyDictionary<Guid, GatewayUpstreamCluster> clusters,
        string authorizeUrl)
    {
        var routeId = route.Id.ToString();

        if (!clusters.ContainsKey(route.UpstreamClusterId))
        {
            return new CompileIssue("missing_cluster", $"路由 {route.Name} 的上游集群不存在。", "route", routeId, route.Name);
        }

        var cluster = clusters[route.UpstreamClusterId];

        if (cluster.PassHost == UpstreamPassHosts.Rewrite && string.IsNullOrWhiteSpace(cluster.UpstreamHost))
        {
            return new CompileIssue(
                "missing_upstream_host",
                $"路由 {route.Name} 的上游集群使用 pass_host=rewrite 但未填写上游 Host。",
                "route",
                routeId,
                route.Name);
        }

        if (route.Protection == RouteProtections.Bearer)
        {
            if (resource is null || application.ResourceIdentifier is null)
            {
                return new CompileIssue(
                    "resource_required",
                    $"路由 {route.Name} 是 bearer 路由，但应用未绑定有效资源。",
                    "route",
                    routeId,
                    route.Name);
            }

            if (!resource.Enabled)
            {
                return new CompileIssue(
                    "resource_disabled",
                    $"路由 {route.Name} 绑定的资源已停用。",
                    "route",
                    routeId,
                    route.Name);
            }

            var allowed = resource.Scopes.ToHashSet(StringComparer.Ordinal);
            var invalid = route.RequiredScopes.FirstOrDefault(x => !allowed.Contains(x));

            if (invalid is not null)
            {
                return new CompileIssue(
                    "scope_not_in_resource",
                    $"路由 {route.Name} 的 Scope {invalid} 不属于资源 {resource.DisplayName}。",
                    "route",
                    routeId,
                    route.Name);
            }

            if (route.RequiredScopes.Count > 0 && route.Methods.Count != 1)
            {
                return new CompileIssue(
                    "scope_method_conflict",
                    $"路由 {route.Name} 带 Scope 时必须且只能匹配一个方法。",
                    "route",
                    routeId,
                    route.Name);
            }

            if (string.IsNullOrWhiteSpace(authorizeUrl))
            {
                return new CompileIssue(
                    "missing_authorize_url",
                    "未配置身份边缘地址，无法发布 bearer 路由。",
                    "route",
                    routeId,
                    route.Name);
            }
        }

        try
        {
            PluginValidator.ValidateAndNormalize(route.Plugins);
        }
        catch (Exception ex) when (ex is Cardo.Shared.Abstractions.BusinessErrorException)
        {
            return new CompileIssue("invalid_plugin", ex.Message, "route", routeId, route.Name);
        }

        return null;
    }

    private static void DetectConflicts(List<GatewayRoute> routes, List<CompileIssue> blocking)
    {
        for (var i = 0; i < routes.Count; i++)
        {
            for (var j = i + 1; j < routes.Count; j++)
            {
                var left = routes[i];
                var right = routes[j];

                if (left.Path != right.Path
                    || left.PathType != right.PathType
                    || !left.Hosts.ToHashSet(StringComparer.OrdinalIgnoreCase)
                        .SetEquals(right.Hosts)
                    || !left.Methods.ToHashSet(StringComparer.OrdinalIgnoreCase)
                        .SetEquals(right.Methods))
                {
                    continue;
                }

                blocking.Add(new CompileIssue(
                    "route_conflict",
                    $"路由 {left.Name} 与 {right.Name} 的 Host、路径与方法完全相同。",
                    "route",
                    left.Id.ToString(),
                    left.Name));
            }
        }
    }

    private static CatalogResource? ResolveResource(
        GatewayApplication application,
        IReadOnlyDictionary<string, CatalogResource> resources)
        => application.ResourceIdentifier is { } identifier
           && resources.TryGetValue(identifier, out var resource)
            ? resource
            : null;

    private static CompiledResource BuildUpstream(GatewayUpstreamCluster cluster, Guid deploymentId)
    {
        var nodes = new JsonObject();

        foreach (var destination in cluster.Destinations
                     .Where(x => x.Enabled)
                     .OrderBy(x => x.Host, StringComparer.Ordinal)
                     .ThenBy(x => x.Port))
        {
            nodes[NodeKey(destination.Host, destination.Port)] = destination.Weight;
        }

        var body = new JsonObject
        {
            ["id"] = cluster.Id.ToString(),
            ["type"] = cluster.LbType,
            ["scheme"] = cluster.Scheme,
            ["nodes"] = nodes,
            ["timeout"] = new JsonObject
            {
                ["connect"] = Number(cluster.ConnectTimeout),
                ["send"] = Number(cluster.SendTimeout),
                ["read"] = Number(cluster.ReadTimeout),
            },
            ["retries"] = cluster.Retries,
            ["pass_host"] = cluster.PassHost,
        };

        if (cluster.PassHost == UpstreamPassHosts.Rewrite && cluster.UpstreamHost is not null)
        {
            body["upstream_host"] = cluster.UpstreamHost;
        }

        if (cluster.HealthCheckEnabled)
        {
            body["checks"] = new JsonObject
            {
                ["active"] = new JsonObject
                {
                    ["type"] = "http",
                    ["http_path"] = cluster.HealthCheckPath,
                    ["timeout"] = cluster.HealthCheckTimeout,
                    ["healthy"] = new JsonObject
                    {
                        ["interval"] = cluster.HealthCheckInterval,
                        ["successes"] = cluster.HealthCheckHealthy,
                    },
                    ["unhealthy"] = new JsonObject
                    {
                        ["interval"] = cluster.HealthCheckInterval,
                        ["http_failures"] = cluster.HealthCheckUnhealthy,
                        ["tcp_failures"] = cluster.HealthCheckUnhealthy,
                    },
                },
            };
        }

        body["labels"] = Labels(GatewayLabels.For("upstream", deploymentId, cluster.Id));
        return Resource("upstream", cluster.Id.ToString(), body);
    }

    private static CompiledResource BuildRoute(
        GatewayRoute route,
        GatewayApplication application,
        JsonObject plugins,
        Guid deploymentId)
    {
        var body = new JsonObject
        {
            ["id"] = route.Id.ToString(),
            ["uri"] = ToApisixUri(route.Path, route.PathType),
            ["priority"] = route.Priority,
            ["upstream_id"] = route.UpstreamClusterId.ToString(),
            ["status"] = 1,
            ["plugins"] = plugins,
        };

        if (route.Hosts.Count > 0)
        {
            body["hosts"] = Strings(route.Hosts);
        }

        if (route.Methods.Count > 0)
        {
            body["methods"] = Strings(route.Methods.Select(x => x.ToUpperInvariant()));
        }

        body["labels"] = Labels(GatewayLabels.ForRoute(
            deploymentId,
            route.Id,
            application.Id));

        return Resource("route", route.Id.ToString(), body);
    }

    private static (JsonObject Plugins, string? Error) BuildPlugins(
        GatewayRoute route,
        string authorizeUrl)
    {
        JsonObject plugins;

        try
        {
            var userPlugins = JsonNode.Parse(route.Plugins) as JsonObject ?? [];
            plugins = PluginValidator.Expand(userPlugins);
        }
        catch (System.Text.Json.JsonException)
        {
            return ([], "invalid_plugin_json");
        }

        var proxy = plugins["proxy-rewrite"] as JsonObject ?? [];
        var headers = proxy["headers"] as JsonObject ?? [];
        StripReserved(headers["set"] as JsonObject);
        StripReserved(headers["add"] as JsonObject);

        var remove = (headers["remove"] as JsonArray)?.ToList() ?? [];
        var names = remove
            .Select(x => x?.GetValue<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        names.Add("X-Cardo-Route-Id");

        if (route.Protection == RouteProtections.Public)
        {
            names.Add("Authorization");
        }

        var removeArray = new JsonArray();
        foreach (var name in names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            removeArray.Add(name);
        }

        headers["remove"] = removeArray;
        proxy["headers"] = headers;
        plugins["proxy-rewrite"] = proxy;

        if (route.Protection == RouteProtections.Bearer)
        {
            if (string.IsNullOrWhiteSpace(authorizeUrl))
            {
                return ([], "missing_authorize_url");
            }

            plugins["forward-auth"] = new JsonObject
            {
                ["uri"] = authorizeUrl,
                ["request_method"] = "POST",
                ["request_headers"] = new JsonArray("Authorization"),
                ["extra_headers"] = new JsonObject { ["X-Cardo-Route-Id"] = "$route_id" },
                ["upstream_headers"] = new JsonArray("Authorization"),
                ["status_on_error"] = 503,
                ["allow_degradation"] = false,
                ["timeout"] = 3000,
                ["keepalive"] = true,
            };
        }

        return (plugins, null);
    }

    private static void StripReserved(JsonObject? headers)
    {
        if (headers is null)
        {
            return;
        }

        foreach (var name in headers.Select(x => x.Key).ToList())
        {
            if (string.Equals(name, "Authorization", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "X-Cardo-Route-Id", StringComparison.OrdinalIgnoreCase))
            {
                headers.Remove(name);
            }
        }
    }

    private static string ToApisixUri(string path, string pathType)
    {
        if (pathType != RoutePathTypes.Prefix)
        {
            return path;
        }

        var trimmed = path.TrimEnd('/');
        return trimmed.Length == 0 ? "/*" : trimmed + "/*";
    }

    private static string NodeKey(string host, int port)
        => host.Contains(':') && !host.StartsWith('[') ? $"[{host}]:{port}" : $"{host}:{port}";

    private static decimal Number(decimal value) => decimal.Parse(
        value.ToString("0.###", CultureInfo.InvariantCulture),
        CultureInfo.InvariantCulture);

    private static CompiledResource Resource(string kind, string id, JsonObject body)
    {
        var normalized = (JsonObject)ResourceNormalizer.Normalize(body);
        return new CompiledResource(kind, id, normalized, ResourceNormalizer.Hash(normalized));
    }

    private static string ComputeHash(IReadOnlyList<CompiledResource> resources)
    {
        var text = string.Join('\n', resources.Select(x => $"{x.Kind}:{x.ResourceId}:{x.Hash}"));
        return ResourceNormalizer.HashText(text);
    }

    private static JsonObject Labels(Dictionary<string, string> labels)
    {
        var result = new JsonObject();
        foreach (var pair in labels)
        {
            result[pair.Key] = pair.Value;
        }

        return result;
    }

    private static JsonArray Strings(IEnumerable<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
        {
            array.Add(value);
        }

        return array;
    }
}
