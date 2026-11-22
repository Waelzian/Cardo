using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 插件位置、依赖与拒绝清单。目录项不工作的地方不展示，保存与编译期也拒绝。
/// 认证插件不进入用户目录，统一由 Cardo 身份链路覆盖。
/// </summary>
public static class PluginSupport
{
    public static readonly IReadOnlyList<string> SystemGenerated =
    [
        "forward-auth", "key-auth", "consumer-restriction", "traffic-split", "proxy-rewrite",
    ];

    public static readonly IReadOnlyList<string> Rejected =
    [
        "serverless-pre-function", "serverless-post-function",
        "ext-plugin-pre-req", "ext-plugin-post-req", "ext-plugin-post-resp",
        "inspect", "public-api", "example-plugin", "grpc-transcode",
        "ai", "openwhisk", "openfunction", "aws-lambda", "azure-functions",
    ];

    public static readonly IReadOnlyList<AuthPlugin> IdentityCovered =
    [
        new("basic-auth", "Cardo 身份链路 / API Key 保护类型"),
        new("jwt-auth", "Cardo OIDC 与 bearer 保护类型"),
        new("hmac-auth", "Cardo OIDC 客户端凭据"),
        new("oauth2", "Cardo OIDC 授权码 / 客户端凭据"),
        new("openid-connect", "Cardo OIDC"),
        new("ldap-auth", "Cardo 身份目录"),
        new("ldap-auth-advanced", "Cardo 身份目录"),
        new("authz-keycloak", "Cardo OIDC"),
        new("authz-casdoor", "Cardo OIDC"),
        new("authz-casbin", "Cardo Scope 授权"),
        new("cas-auth", "Cardo OIDC"),
        new("saml-auth", "Cardo OIDC"),
        new("dingtalk-auth", "Cardo OIDC"),
        new("feishu-auth", "Cardo OIDC"),
        new("wolf-rbac", "Cardo Scope 授权"),
        new("multi-auth", "Cardo 身份链路"),
        new("jwe-decrypt", "Cardo OIDC 令牌加密"),
        new("opa", "Cardo Scope 授权"),
        new("opentracing", "不开放，使用 opentelemetry"),
    ];

    public static readonly IReadOnlyList<string> StreamPluginNames =
        ["ip-restriction", "limit-conn", "mqtt-proxy", "traffic-split", "syslog"];

    /// <summary>系统段只读插件；同名插件在用户目录中的用户段仍可配置（proxy-rewrite 例外）。</summary>
    public static readonly IReadOnlyList<string> SystemReadOnlyForUsers =
        ["proxy-rewrite"];

    private static readonly IReadOnlyDictionary<string, AuthPlugin> AuthByName =
        IdentityCovered.ToDictionary(x => x.Name, StringComparer.Ordinal);

    private static readonly Dictionary<string, string[]> StaticEncryptFields = new(StringComparer.Ordinal)
    {
        ["csrf"] = ["key"],
    };

    /// <summary>插件 schema 的 encrypt_fields 与类型化静态表合并；这些字段按密钥处理。</summary>
    public static IReadOnlyList<string> EncryptFields(string pluginName, System.Text.Json.Nodes.JsonObject? schema)
    {
        var fields = new List<string>();

        if (schema?["encrypt_fields"] is System.Text.Json.Nodes.JsonArray encrypted)
        {
            fields.AddRange(encrypted
                .Select(x => x?.GetValue<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!));
        }

        if (StaticEncryptFields.TryGetValue(pluginName, out var staticFields))
        {
            fields.AddRange(staticFields);
        }

        return fields.Distinct(StringComparer.Ordinal).ToList();
    }

    public static bool IsRejected(string name) => Rejected.Contains(name, StringComparer.Ordinal);

    public static bool IsIdentityCovered(string name) => AuthByName.ContainsKey(name);

    public static bool IsSystemGenerated(string name) => SystemGenerated.Contains(name, StringComparer.Ordinal);

    public static bool IsSystemReadOnlyForUsers(string name)
        => SystemReadOnlyForUsers.Contains(name, StringComparer.Ordinal);

    public static AuthPlugin? FindIdentityCovered(string name) => AuthByName.GetValueOrDefault(name);

    public static bool IsStreamPlugin(string name) => StreamPluginNames.Contains(name, StringComparer.Ordinal);

    /// <summary>插件可挂载的位置；未知插件默认只允许路由。</summary>
    public static IReadOnlyList<string> Positions(string name)
    {
        var typed = PluginCatalog.Find(name);
        if (typed is not null)
        {
            return typed.Positions;
        }

        if (IsStreamPlugin(name))
        {
            return [PluginPositions.Stream];
        }

        if (IsSystemGenerated(name))
        {
            return [];
        }

        return [PluginPositions.Route, PluginPositions.Global, PluginPositions.ConsumerGroup];
    }

    public static bool AllowsPosition(string name, string position)
        => Positions(name).Contains(position, StringComparer.Ordinal);

    public static bool RequiresConsumer(string name)
        => name is "acl" or "consumer-restriction" or "attach-consumer-label";

    public static bool RequiresApiKeyAuth(string name) => name is "acl" or "consumer-restriction";

    public static string? RequiredUpstreamScheme(string name) => name switch
    {
        "kafka-proxy" => "kafka",
        "websocket-proxy" => "ws",
        _ => null,
    };

    public static bool HasMetadataSchema(string name, string? schemaJson)
        => schemaJson?.Contains("\"metadata_schema\"", StringComparison.Ordinal) == true
           || name is "http-logger" or "tcp-logger" or "udp-logger" or "kafka-logger"
               or "syslog" or "file-logger" or "clickhouse-logger" or "elasticsearch-logger"
               or "sls-logger" or "splunk-hec-logging" or "google-cloud-logging"
               or "rocketmq-logger" or "tencent-cloud-cls" or "skywalking-logger"
               or "skywalking" or "error-log-logger" or "limit-count" or "prometheus"
               or "cors" or "oas-validator" or "csrf" or "uri-blocker" or "mocking"
               or "request-validation" or "data-mask" or "real-ip" or "proxy-cache"
               or "loki-logger" or "aws-lambda" or "azure-functions" or "openwhisk"
               or "openfunction" or "loggly" or "lago";

    /// <summary>按插件名与位置过滤，禁止把插件挂到不工作的位置。</summary>
    public static void EnsurePosition(string name, string position)
    {
        if (IsRejected(name))
        {
            throw Invalid($"插件 {name} 不在开放范围内。");
        }

        if (IsIdentityCovered(name))
        {
            throw Invalid($"插件 {name} 由 Cardo 身份链路覆盖，不能单独配置。");
        }

        if (IsSystemGenerated(name) && position != PluginPositions.Route)
        {
            throw Invalid($"插件 {name} 由系统生成，不能挂在 {position}。");
        }

        if (position == PluginPositions.Global
            && (name == "cors" || IsSystemGenerated(name)))
        {
            throw Invalid($"插件 {name} 不允许挂在全局。");
        }

        if (position == PluginPositions.ConsumerGroup && IsSystemGenerated(name))
        {
            throw Invalid($"插件 {name} 不允许挂在消费者组。");
        }

        if (!AllowsPosition(name, position))
        {
            throw Invalid($"插件 {name} 不能挂在 {position}。");
        }
    }

    private static Shared.Abstractions.BusinessErrorException Invalid(string message)
        => Shared.Abstractions.BusinessErrorException.Invalid("invalid_plugin", message);

    public sealed record AuthPlugin(string Name, string CoveredBy);
}
