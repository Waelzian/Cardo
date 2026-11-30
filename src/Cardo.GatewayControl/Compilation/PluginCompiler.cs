using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 路由/全局/消费者组插件编译：用户插件按目录校验，系统插件按保护类型、分流与绑定生成。
/// encrypt_fields 字段从草稿密钥取值，body 中移除明文并记录到 CompiledSecret。
/// </summary>
public static class PluginCompiler
{
    public static JsonObject BuildRoutePlugins(
        CompileContext context,
        GatewayRoute route,
        GatewayUpstreamCluster upstream,
        List<CompiledSecret> secrets,
        List<ResourceDependency> dependencies)
    {
        var stream = route.Kind == RouteKinds.Stream;
        var position = stream ? PluginPositions.Stream : PluginPositions.Route;
        var schemas = stream ? context.Input.StreamPluginSchemas : context.Input.PluginSchemas;
        var userPlugins = RouteModelJson.ParsePlugins(route.Plugins);
        var plane = RouteAuthPlanes.Resolve(context.Input.IdentityMode, route.Protection);
        var normalized = PluginValidator.ValidateAndNormalize(
            userPlugins.ToJsonString(),
            new PluginValidationContext(
                position,
                route.Protection == RouteProtections.ApiKey,
                upstream.Scheme,
                schemas,
                context.Input.Policy,
                plane));

        ApplyEncryptFields(
            context,
            "route",
            route.Id.ToString(),
            SnapshotResourceKinds.Route,
            route.Id.ToString(),
            normalized,
            schemas,
            secrets,
            position);

        if (!stream && GatewayIdentityModes.UsesCardo(context.Input.IdentityMode))
        {
            ApplyProxyRewrite(normalized, route.Protection);

            if (route.Protection == RouteProtections.Bearer)
            {
                ApplyForwardAuth(context, route, normalized, secrets);
            }
            else if (route.Protection == RouteProtections.ApiKey)
            {
                ApplyApiKeyProtection(context, route, normalized, dependencies);
            }
        }

        if (!stream)
        {
            ApplyTrafficSplit(context, route, normalized, dependencies);
        }

        return normalized;
    }

    public static JsonObject BuildSimplePlugins(
        CompileContext context,
        string position,
        string ownerKind,
        string ownerId,
        string resourceKind,
        string pluginsJson,
        List<CompiledSecret> secrets,
        string? upstreamScheme = null)
    {
        var parsed = RouteModelJson.ParsePlugins(pluginsJson);
        var normalized = PluginValidator.ValidateAndNormalize(
            parsed.ToJsonString(),
            new PluginValidationContext(
                position,
                false,
                upstreamScheme,
                context.Input.PluginSchemas,
                context.Input.Policy));

        ApplyEncryptFields(
            context,
            ownerKind,
            ownerId,
            resourceKind,
            ownerId,
            normalized,
            context.Input.PluginSchemas,
            secrets,
            position);
        return normalized;
    }

    private static void ApplyEncryptFields(
        CompileContext context,
        string ownerKind,
        string ownerId,
        string resourceKind,
        string resourceId,
        JsonObject plugins,
        IReadOnlyDictionary<string, JsonObject> schemas,
        List<CompiledSecret> secrets,
        string position)
    {
        foreach (var pair in plugins.ToList())
        {
            if (pair.Value is not JsonObject instance)
            {
                continue;
            }

            foreach (var field in PluginSupport.EncryptFields(
                         pair.Key,
                         schemas.GetValueOrDefault(pair.Key),
                         context.Input.Policy.EncryptFieldsFor(pair.Key, position),
                         instance))
            {
                var stored = context.PluginSecret(ownerKind, ownerId, $"{pair.Key}.{field}");
                var inline = SecretPaths.Read(instance, field);
                var value = stored ?? (inline == "__cardo_secret__" ? null : inline);

                if (string.IsNullOrEmpty(value))
                {
                    // 字段是占位符但找不到密钥行：不能把占位符原样发给 APISIX。
                    if (inline == "__cardo_secret__")
                    {
                        context.Block(
                            "plugin_secret_missing",
                            $"插件 {pair.Key} 的密钥字段 {field} 缺少可用密钥，请重新填写。",
                            resourceKind,
                            resourceId);
                    }

                    continue;
                }

                SecretPaths.Set(instance, field, SecretMarker.Generic);
                secrets.Add(new CompiledSecret(
                    resourceKind,
                    resourceId,
                    $"plugins.{pair.Key}.{field}",
                    value));
            }
        }
    }

    private static void ApplyProxyRewrite(JsonObject plugins, string protection)
    {
        var proxy = plugins["proxy-rewrite"] as JsonObject ?? [];
        var headers = proxy["headers"] as JsonObject ?? [];
        StripReserved(headers["set"] as JsonObject);
        StripReserved(headers["add"] as JsonObject);

        var remove = (headers["remove"] as JsonArray)?.ToList() ?? [];
        var names = remove
            .Select(x => x?.GetValue<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        names.Add("X-Cardo-Route-Id");

        if (protection == RouteProtections.Anonymous)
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
    }

    private static void ApplyForwardAuth(
        CompileContext context,
        GatewayRoute route,
        JsonObject plugins,
        List<CompiledSecret> secrets)
    {
        if (string.IsNullOrWhiteSpace(context.Input.EdgeSharedKey))
        {
            // 没有共享密钥时不允许生成 forward-auth：否则边缘会（或曾经会）放行全部请求。
            context.Block(
                "edge_key_missing",
                "bearer 路由需要配置边缘共享密钥（Gateway:IdentityEdge:EdgeSharedKey）。",
                SnapshotResourceKinds.Route,
                route.Id.ToString(),
                route.Name);
            return;
        }

        var extraHeaders = new JsonObject
        {
            ["X-Cardo-Route-Id"] = "$route_id",
            ["X-Cardo-Method"] = "$request_method",
            ["X-Request-Id"] = "$apisix_request_id",
            ["X-Cardo-Edge-Key"] = SecretMarker.Generic,
        };

        // GW-17：边缘共享密钥只进入 snapshot_secrets；body/步骤/观测保留指纹占位符。
        secrets.Add(new CompiledSecret(
            SnapshotResourceKinds.Route,
            route.Id.ToString(),
            "plugins.forward-auth.extra_headers.X-Cardo-Edge-Key",
            context.Input.EdgeSharedKey));

        plugins["forward-auth"] = new JsonObject
        {
            ["uri"] = context.Input.AuthorizeUrl,
            ["request_method"] = "GET",
            ["request_headers"] = new JsonArray("Authorization"),
            ["extra_headers"] = extraHeaders,
            ["upstream_headers"] = new JsonArray("Authorization"),
            ["client_headers"] = new JsonArray("WWW-Authenticate"),
            ["max_req_body_size"] = 1,
            ["status_on_error"] = 503,
            ["allow_degradation"] = false,
            ["timeout"] = 3000,
            ["keepalive"] = true,
        };
    }

    private static void ApplyApiKeyProtection(
        CompileContext context,
        GatewayRoute route,
        JsonObject plugins,
        List<ResourceDependency> dependencies)
    {
        plugins["key-auth"] = new JsonObject { ["hide_credentials"] = true };

        var bindings = context.BindingsByRoute.GetValueOrDefault(route.Id) ?? [];
        var consumers = bindings
            .Where(x => x.ConsumerId is not null)
            .Select(x => context.Consumers.GetValueOrDefault(x.ConsumerId!.Value))
            .Where(x => x is not null)
            .Select(x => x!)
            .ToList();

        var groups = bindings
            .Where(x => x.ConsumerGroupId is not null)
            .Select(x => context.Groups.GetValueOrDefault(x.ConsumerGroupId!.Value))
            .Where(x => x is not null)
            .Select(x => x!)
            .ToList();

        if (consumers.Count > 0)
        {
            plugins["consumer-restriction"] = new JsonObject
            {
                ["type"] = "consumer_name",
                ["whitelist"] = CompileJson.Strings(consumers.Select(x => x.Username)),
            };

            foreach (var consumer in consumers)
            {
                dependencies.Add(new ResourceDependency(SnapshotResourceKinds.Consumer, consumer.Id.ToString()));
            }

            return;
        }

        plugins["consumer-restriction"] = new JsonObject
        {
            ["type"] = "consumer_group_id",
            ["whitelist"] = CompileJson.Strings(groups.Select(x => x.Id.ToString())),
        };

        foreach (var group in groups)
        {
            dependencies.Add(new ResourceDependency(SnapshotResourceKinds.ConsumerGroup, group.Id.ToString()));
        }
    }

    private static void ApplyTrafficSplit(
        CompileContext context,
        GatewayRoute route,
        JsonObject plugins,
        List<ResourceDependency> dependencies)
    {
        var split = RouteModelJson.ParseTrafficSplit(route.TrafficSplit);

        if (split.Rules.Count == 0)
        {
            return;
        }

        var rules = new JsonArray();

        foreach (var rule in split.Rules)
        {
            var match = RouteExpression.CompileConditions(
                rule.Conditions,
                $"路由 {route.Name} 的分流规则");

            var weighted = new JsonArray();

            foreach (var target in rule.Targets)
            {
                if (!context.Clusters.TryGetValue(target.ClusterId, out var cluster)
                    || cluster.DeploymentId != route.DeploymentId
                    || cluster.Destinations.All(x => !x.Enabled))
                {
                    context.Block(
                        "invalid_split_target",
                        $"路由 {route.Name} 的分流规则引用了不可用的上游集群。",
                        "route",
                        route.Id.ToString(),
                        route.Name);
                    continue;
                }

                weighted.Add(new JsonObject
                {
                    ["upstream_id"] = target.ClusterId.ToString(),
                    ["weight"] = target.Weight,
                });

                dependencies.Add(new ResourceDependency(
                    SnapshotResourceKinds.Upstream,
                    target.ClusterId.ToString()));
            }

            if (weighted.Count > 0)
            {
                rules.Add(new JsonObject
                {
                    ["match"] = new JsonArray(new JsonObject { ["vars"] = match }),
                    ["weighted_upstreams"] = weighted,
                });
            }
        }

        if (rules.Count > 0)
        {
            plugins["traffic-split"] = new JsonObject { ["rules"] = rules };
        }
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
                || string.Equals(name, "X-Cardo-Route-Id", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "X-Cardo-Edge-Key", StringComparison.OrdinalIgnoreCase))
            {
                headers.Remove(name);
            }
        }
    }
}
