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
        "cardo-auth", "cardo-auth-logger", "forward-auth", "key-auth", "consumer-restriction",
        "traffic-split", "proxy-rewrite",
    ];

    public static readonly IReadOnlyList<string> Rejected =
    [
        "serverless-pre-function", "serverless-post-function",
        "ext-plugin-pre-req", "ext-plugin-post-req", "ext-plugin-post-resp",
        "inspect", "public-api", "example-plugin",
        "ai", "openwhisk", "openfunction", "aws-lambda", "azure-functions",
        "openapi-to-mcp", "exit-transformer", "server-info", "node-status",
    ];

    /// <summary>默认关闭、可在部署级开关下开放的高风险插件；开启需双人审批。</summary>
    public static readonly IReadOnlyList<string> Unsafe =
    [
        "serverless-pre-function", "serverless-post-function",
        "ext-plugin-pre-req", "ext-plugin-post-req", "ext-plugin-post-resp",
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

    /// <summary>只注册在 stream 子系统的插件；HTTP/stream 双注册的插件不在此列。</summary>
    public static readonly IReadOnlyList<string> StreamPluginNames = ["mqtt-proxy"];

    /// <summary>HTTP 与 stream 双注册、但未类型化的插件；两个子系统都要允许保存。</summary>
    public static readonly IReadOnlyList<string> DualSubsystemNames = ["syslog"];

    private static readonly IReadOnlyDictionary<string, AuthPlugin> AuthByName =
        IdentityCovered.ToDictionary(x => x.Name, StringComparer.Ordinal);

    private static readonly Dictionary<string, string[]> StaticEncryptFields = new(StringComparer.Ordinal)
    {
        ["csrf"] = ["key"],
        ["limit-req"] = ["redis_password"],
        ["limit-conn"] = ["redis_password"],
        ["limit-count"] = ["redis_password", "sentinel_password"],
        ["forward-auth"] = ["extra_headers.X-Cardo-Edge-Key"],
        ["cardo-auth"] = ["redis.password", "idp.service_token"],
        ["cardo-auth-logger"] = ["sink.password"],
        // 以下插件在 APISIX schema 里没有声明 encrypt_fields，但字段本身就是凭据；
        // 手工建原生资源或消费者凭据时也要按密钥处理，避免明文进入快照/观测。
        ["key-auth"] = ["key"],
        ["jwt-auth"] = ["secret", "private_key"],
        ["basic-auth"] = ["password"],
        ["hmac-auth"] = ["secret_key"],
        ["oauth2"] = ["client_secret"],
        ["authz-keycloak"] = ["client_secret"],
        ["openid-connect"] = ["client_secret"],
    };

    /// <summary>插件 schema 的 encrypt_fields 与类型化静态表合并；这些字段按密钥处理。</summary>
    public static IReadOnlyList<string> EncryptFields(
        string pluginName,
        System.Text.Json.Nodes.JsonObject? schema,
        IEnumerable<string>? additional = null,
        System.Text.Json.Nodes.JsonObject? instance = null)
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

        if (additional is not null)
        {
            fields.AddRange(additional.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        // 手配 forward-auth 时 extra_headers 常放共享密钥；系统生成的头不按密钥处理。
        if (instance is not null
            && pluginName == "forward-auth"
            && instance["extra_headers"] is System.Text.Json.Nodes.JsonObject extraHeaders)
        {
            fields.AddRange(extraHeaders
                .Select(x => x.Key)
                .Where(x => !ForwardAuthSystemHeaders.Contains(x))
                .Select(x => $"extra_headers.{x}"));
        }

        return fields.Distinct(StringComparer.Ordinal).ToList();
    }

    private static readonly HashSet<string> ForwardAuthSystemHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "X-Cardo-Route-Id",
        "X-Cardo-Method",
        "X-Cardo-Edge-Key",
        "X-Request-Id",
    };

    public static bool IsRejected(string name) => Rejected.Contains(name, StringComparer.Ordinal);

    public static bool IsUnsafe(string name) => Unsafe.Contains(name, StringComparer.Ordinal);

    /// <summary>拒绝清单永久关闭；不安全插件只在部署开关打开时开放。</summary>
    public static bool IsRejected(string name, bool unsafeEnabled)
        => IsRejected(name) || (IsUnsafe(name) && !unsafeEnabled);

    public static bool IsIdentityCovered(string name) => AuthByName.ContainsKey(name);

    public static bool IsSystemGenerated(string name) => SystemGenerated.Contains(name, StringComparer.Ordinal);

    /// <summary>拒绝清单、Cardo 身份覆盖与系统生成插件不开放元数据配置。</summary>
    public static bool IsMetadataConfigurable(string name)
        => !Rejected.Contains(name, StringComparer.Ordinal)
           && !IsIdentityCovered(name)
           && !IsSystemGenerated(name);

    public static AuthPlugin? FindIdentityCovered(string name) => AuthByName.GetValueOrDefault(name);

    public static bool IsStreamPlugin(string name) => StreamPluginNames.Contains(name, StringComparer.Ordinal);

    public static bool IsDualSubsystem(string name) => DualSubsystemNames.Contains(name, StringComparer.Ordinal);

    /// <summary>插件可挂载的位置；未知插件默认只允许路由。</summary>
    public static IReadOnlyList<string> Positions(string name)
    {
        var typed = PluginCatalog.Find(name);
        if (typed is not null)
        {
            return typed.Positions;
        }

        // 链路追踪插件只对路由/全局有意义，消费者组不提供。
        if (name is "opentelemetry" or "zipkin" or "skywalking")
        {
            return [PluginPositions.Route, PluginPositions.Global];
        }

        if (IsStreamPlugin(name))
        {
            return [PluginPositions.Stream];
        }

        if (IsDualSubsystem(name))
        {
            return
            [
                PluginPositions.Route, PluginPositions.Global, PluginPositions.ConsumerGroup,
                PluginPositions.Stream,
            ];
        }

        if (IsSystemGenerated(name))
        {
            return [];
        }

        // 未知插件（含自定义插件）默认只允许路由；扩展位置由 Phase 4 插件包显式声明。
        return [PluginPositions.Route];
    }

    public static bool AllowsPosition(string name, string position)
        => Positions(name).Contains(position, StringComparer.Ordinal);

    public static bool RequiresConsumer(string name)
        => name is "acl" or "consumer-restriction" or "attach-consumer-label";

    public static bool RequiresApiKeyAuth(string name)
        => name is "acl" or "consumer-restriction" or "attach-consumer-label";

    /// <summary>limit 系列支持按调用方限流：key_type=var + key=consumer_name。</summary>
    public static bool SupportsConsumerKey(string name)
        => name is "limit-req" or "limit-conn" or "limit-count";

    public static string? RequiredUpstreamScheme(string name) => name switch
    {
        "kafka-proxy" => "kafka",
        "websocket-proxy" => "ws",
        _ => null,
    };

    /// <summary>按插件名、位置与认证平面过滤，禁止把插件挂到不工作的位置。</summary>
    public static void EnsurePosition(
        string name,
        string position,
        PluginPolicySnapshot? policy = null,
        string plane = RouteAuthPlanes.None)
    {
        if (IsRejected(name, policy?.UnsafePluginsEnabled ?? false))
        {
            throw InvalidField(name, $"插件 {name} 不在开放范围内。");
        }

        if (policy?.Find(name, position) is { Enabled: false })
        {
            throw InvalidField(name, $"插件 {name} 已被该部署的目录覆盖禁用。");
        }

        var access = AuthPluginPolicy.Decide(name, position, plane);

        if (!access.Allowed)
        {
            throw InvalidField(name, AuthPluginPolicy.ReasonMessage(name, access));
        }

        if (position == PluginPositions.Global
            && (name == "cors" || IsSystemGenerated(name)))
        {
            throw InvalidField(name, $"插件 {name} 不允许挂在全局。");
        }

        if (position == PluginPositions.ConsumerGroup && IsSystemGenerated(name))
        {
            throw InvalidField(name, $"插件 {name} 不允许挂在消费者组。");
        }

        var positions = policy?.Positions(name, position) ?? Positions(name);

        if (!positions.Contains(position, StringComparer.Ordinal))
        {
            throw InvalidField(name, $"插件 {name} 不能挂在 {position}。");
        }
    }

    private static Shared.Abstractions.BusinessErrorException InvalidField(string name, string message)
        => Shared.Abstractions.BusinessErrorException.InvalidField("invalid_plugin", name, message);

    public sealed record AuthPlugin(string Name, string CoveredBy);
}
