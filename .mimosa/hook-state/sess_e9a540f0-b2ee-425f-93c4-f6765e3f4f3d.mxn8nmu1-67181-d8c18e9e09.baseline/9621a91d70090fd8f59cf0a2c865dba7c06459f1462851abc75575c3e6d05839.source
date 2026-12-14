using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.Shared.Endpoints;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// bearer 路由的 cardo-auth 插件配置：Redis 映射、IdP resolve、RoutePolicy 与刷新/熔断参数。
/// 密钥只以占位符进入快照，真实值通过 CompiledSecret 进入 snapshot_secrets。
/// </summary>
public static class CardoAuthCompiler
{
    public static void Apply(
        CompileContext context,
        GatewayRoute route,
        GatewayApplication application,
        JsonObject plugins,
        List<CompiledSecret> secrets)
    {
        var auth = context.Input.CardoAuth;

        if (string.IsNullOrWhiteSpace(auth.ResolveUrl)
            || string.IsNullOrWhiteSpace(auth.ServiceToken)
            || string.IsNullOrWhiteSpace(auth.Redis.Host))
        {
            context.Block(
                "cardo_auth_config_missing",
                "bearer 路由需要 Gateway:CardoAuth 的 Redis 地址、resolve 地址与服务令牌。",
                SnapshotResourceKinds.Route,
                route.Id.ToString(),
                route.Name);
            return;
        }

        if (CardoUrl.IsLoopback(auth.ResolveUrl))
        {
            context.Warn(
                "Gateway:CardoAuth:ResolveUrl 是回环地址；容器内 APISIX 会解析到自身。"
                + "只有宿主机原生 APISIX 可使用回环地址，容器部署请改为容器可达的服务名。");
        }

        var redis = new JsonObject
        {
            ["host"] = auth.Redis.Host,
            ["port"] = auth.Redis.Port,
            ["database"] = auth.Redis.Database,
            ["connect_timeout_ms"] = auth.Redis.ConnectTimeoutMs,
            ["read_timeout_ms"] = auth.Redis.ReadTimeoutMs,
            ["key_prefix"] = auth.Redis.KeyPrefix,
        };

        if (!string.IsNullOrWhiteSpace(auth.Redis.Password))
        {
            redis["password"] = SecretMarker.Generic;
            secrets.Add(new CompiledSecret(
                SnapshotResourceKinds.Route,
                route.Id.ToString(),
                "plugins.cardo-auth.redis.password",
                auth.Redis.Password));
        }

        var idp = new JsonObject
        {
            ["url"] = auth.ResolveUrl,
            ["service_token"] = SecretMarker.Generic,
            ["gateway_id"] = context.Input.GatewayName,
            ["connect_timeout_ms"] = auth.ResolveConnectTimeoutMs,
            ["read_timeout_ms"] = auth.ResolveReadTimeoutMs,
            ["tls_verify"] = auth.ResolveTlsVerify,
        };

        secrets.Add(new CompiledSecret(
            SnapshotResourceKinds.Route,
            route.Id.ToString(),
            "plugins.cardo-auth.idp.service_token",
            auth.ServiceToken));

        var methodScopes = new JsonObject();
        foreach (var pair in RoutePolicyBuilder.MethodScopes(route))
        {
            methodScopes[pair.Key.ToUpperInvariant()] = new JsonArray(
                pair.Value.Select(x => (JsonNode?)x).ToArray());
        }

        plugins["cardo-auth"] = new JsonObject
        {
            ["redis"] = redis,
            ["idp"] = idp,
            ["resource"] = application.ResourceIdentifier,
            ["method_scopes"] = methodScopes,
            ["refresh"] = new JsonObject
            {
                ["leeway_seconds"] = auth.RefreshLeewaySeconds,
                ["lock_ttl_ms"] = auth.RefreshLockTtlMs,
                ["wait_ms"] = auth.RefreshWaitMs,
            },
            ["breaker"] = new JsonObject
            {
                ["failure_threshold"] = auth.BreakerFailureThreshold,
                ["open_seconds"] = auth.BreakerOpenSeconds,
            },
            ["fallback"] = new JsonObject
            {
                ["rate_per_second"] = auth.FallbackRatePerGateway,
            },
        };
    }
}
