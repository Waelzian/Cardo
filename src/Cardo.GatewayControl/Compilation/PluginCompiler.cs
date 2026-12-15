using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 路由/全局/消费者组插件编译：用户插件按目录校验，系统插件按保护类型、分流与绑定生成。
/// encrypt_fields 字段从草稿密钥取值，body 中移除明文并记录到 CompiledSecret。
/// </summary>
public static partial class PluginCompiler
{
    public static JsonObject BuildRoutePlugins(
        CompileContext context,
        GatewayRoute route,
        GatewayApplication application,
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
                CardoAuthCompiler.Apply(context, route, application, normalized, secrets);
            }
            else if (route.Protection == RouteProtections.ApiKey)
            {
                ApplyApiKeyProtection(context, route, normalized, dependencies);
            }
        }

        if (!stream)
        {
            ApplyTrafficSplit(context, route, normalized, dependencies);
            ApplyLogPipeline(context, route, normalized, secrets);
        }

        return normalized;
    }

    /// <summary>
    /// 系统日志插件：所有 HTTP 路由统一注入，用户不可覆盖。
    /// 只把低基数标签与采样参数写进插件配置；ClickHouse 口令以占位符入快照。
    /// </summary>
    private static void ApplyLogPipeline(
        CompileContext context,
        GatewayRoute route,
        JsonObject plugins,
        List<CompiledSecret> secrets)
    {
        var options = context.Input.LogPipeline;

        if (!options.Enabled || string.IsNullOrWhiteSpace(options.SinkUrl))
        {
            return;
        }

        plugins["cardo-auth-logger"] = new JsonObject
        {
            ["gateway_id"] = context.Input.GatewayName,
            ["gateway_ref"] = context.Input.DeploymentId.ToString(),
            ["sink"] = new JsonObject
            {
                ["url"] = options.SinkUrl,
                ["database"] = options.Database,
                ["table"] = options.Table,
                ["username"] = options.Username,
                ["password"] = string.IsNullOrWhiteSpace(options.Password)
                    ? string.Empty
                    : SecretMarker.Generic,
            },
            ["sample"] = new JsonObject
            {
                ["allow"] = options.SampleAllow,
                ["denied"] = options.SampleDenied,
                ["first_n"] = options.FirstNPerWindow,
                ["window_seconds"] = options.WindowSeconds,
                ["bucket_per_second"] = options.BucketPerSecond,
            },
            ["batch"] = new JsonObject
            {
                ["size"] = options.BatchSize,
                ["flush_interval_ms"] = options.FlushIntervalMs,
                ["max_buffer"] = options.MaxBuffer,
            },
            ["timeouts"] = new JsonObject
            {
                ["connect_ms"] = options.ConnectTimeoutMs,
                ["read_ms"] = options.ReadTimeoutMs,
            },
            ["always_reasons"] = new JsonArray(
                "redis_unavailable",
                "idp_unavailable",
                "internal_error",
                "jwt_unavailable",
                "jwt_expired"),
        };

        if (options.Stream is { Enabled: true })
        {
            plugins["cardo-auth-logger"]!["stream"] = new JsonObject
            {
                ["enabled"] = true,
                ["table"] = options.Stream.Table,
                ["sample_allow"] = options.Stream.SampleAllow,
                ["batch"] = new JsonObject
                {
                    ["size"] = options.Stream.BatchSize,
                    ["flush_interval_ms"] = options.Stream.FlushIntervalMs,
                    ["max_buffer"] = options.Stream.MaxBuffer,
                },
            };
        }

        // 系统插件：用户不可覆盖，保证流表拿到代理链中的客户端地址。
        if (options.RealIp.Enabled && !string.IsNullOrWhiteSpace(options.RealIp.Source))
        {
            var trusted = new JsonArray();
            foreach (var address in options.RealIp.TrustedAddresses ?? [])
            {
                if (!string.IsNullOrWhiteSpace(address))
                {
                    trusted.Add(address.Trim());
                }
            }

            var realIp = new JsonObject
            {
                ["source"] = options.RealIp.Source,
                ["recursive"] = options.RealIp.Recursive,
            };

            if (trusted.Count > 0)
            {
                realIp["trusted_addresses"] = trusted;
            }

            plugins["real-ip"] = realIp;
        }

        if (!string.IsNullOrWhiteSpace(options.Password))
        {
            secrets.Add(new CompiledSecret(
                SnapshotResourceKinds.Route,
                route.Id.ToString(),
                "plugins.cardo-auth-logger.sink.password",
                options.Password));
        }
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
}
