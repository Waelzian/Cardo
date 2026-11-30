using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 类型化插件目录：约 24 个高频插件由我们定义字段、类型、枚举与安全默认值。
/// 复杂嵌套字段用 json 类型保留原始对象，但仍受服务端基础校验与 APISIX schema 兜底。
/// </summary>
public static class PluginCatalog
{
    private static readonly PluginField[] RedisFields =
    [
        When(Text("redis_host", description: "Redis 主机；policy=redis 时必填。"), "policy", "redis"),
        When(Integer("redis_port", min: 1, defaultValue: 6379), "policy", "redis"),
        When(Text("redis_username"), "policy", "redis"),
        When(Text("redis_password", description: "Redis 密码，按密钥保存。"), "policy", "redis"),
        When(Integer("redis_database", min: 0, defaultValue: 0), "policy", "redis"),
        When(Integer("redis_timeout", min: 1, defaultValue: 1000), "policy", "redis"),
        When(Boolean("redis_ssl", false), "policy", "redis"),
        When(Boolean("redis_ssl_verify", false), "policy", "redis"),
        When(Text("redis_server_name"), "policy", "redis"),
        When(Integer("redis_keepalive_timeout", min: 1000, defaultValue: 10000), "policy", "redis"),
        When(Integer("redis_keepalive_pool", min: 1, defaultValue: 100), "policy", "redis"),
    ];

    private static readonly PluginField[] RedisClusterFields =
    [
        When(
            StringList("redis_cluster_nodes", description: "节点地址，例如 127.0.0.1:6379。"),
            "policy",
            "redis-cluster"),
        When(Text("redis_cluster_name"), "policy", "redis-cluster"),
        When(Text("redis_password", description: "Redis 密码，按密钥保存。"), "policy", "redis-cluster"),
        When(Integer("redis_timeout", min: 1, defaultValue: 1000), "policy", "redis-cluster"),
        When(Boolean("redis_cluster_ssl", false), "policy", "redis-cluster"),
        When(Boolean("redis_cluster_ssl_verify", false), "policy", "redis-cluster"),
        When(
            Integer("redis_keepalive_timeout", min: 1000, defaultValue: 10000),
            "policy",
            "redis-cluster"),
        When(Integer("redis_keepalive_pool", min: 1, defaultValue: 100), "policy", "redis-cluster"),
    ];

    private static readonly PluginField[] RedisSentinelFields =
    [
        When(
            JsonArrayField("redis_sentinels", description: "哨兵节点数组：[{\"host\":\"…\",\"port\":26379}]。"),
            "policy",
            "redis-sentinel"),
        When(Text("redis_master_name"), "policy", "redis-sentinel"),
        When(
            Enum("redis_role", ["master", "slave"], defaultValue: "master"),
            "policy",
            "redis-sentinel"),
        When(Integer("redis_connect_timeout", min: 1, defaultValue: 1000), "policy", "redis-sentinel"),
        When(Integer("redis_read_timeout", min: 1, defaultValue: 1000), "policy", "redis-sentinel"),
        When(
            Integer("redis_keepalive_timeout", min: 1, defaultValue: 60000),
            "policy",
            "redis-sentinel"),
        When(Integer("redis_database", min: 0, defaultValue: 0), "policy", "redis-sentinel"),
        When(Text("redis_username"), "policy", "redis-sentinel"),
        When(Text("redis_password", description: "Redis 密码，按密钥保存。"), "policy", "redis-sentinel"),
        When(Text("sentinel_username"), "policy", "redis-sentinel"),
        When(
            Text("sentinel_password", description: "哨兵密码，按密钥保存。"),
            "policy",
            "redis-sentinel"),
    ];

    public static readonly IReadOnlyList<PluginDefinition> Plugins =
    [
        Row(
            "limit-req",
            "请求速率限制",
            "按变量做漏桶限速。",
            [
                Number("rate", required: true, min: 1, description: "每秒允许的请求数。"),
                Number("burst", required: true, min: 0, description: "允许的突发请求数。"),
                Text("key", required: true, description: "限速键变量，例如 remote_addr 或 http_x_key。"),
                Enum(
                    "key_type",
                    ["var", "var_combination"],
                    defaultValue: "var",
                    description: "key 的解释方式；按调用方限流使用 var + consumer_name。"),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 503),
                Boolean("nodelay", defaultValue: false),
                Enum("policy", ["local", "redis", "redis-cluster"], defaultValue: "local"),
                Boolean("allow_degradation", defaultValue: false),
                Text("rejected_msg"),
                ..RedisFields,
                ..RedisClusterFields,
            ]),
        Row(
            "limit-conn",
            "并发连接限制",
            "限制单键的并发连接数。",
            [
                NumberOrVariable("conn", min: 1, description: "普通模式必填；使用 rules 时可省略。"),
                NumberOrVariable("burst", min: 0),
                Number("default_conn_delay", min: 0, defaultValue: 0.1),
                Text("key", description: "普通模式必填；rules 模式在规则内提供。"),
                Enum(
                    "key_type",
                    ["var", "var_combination"],
                    defaultValue: "var",
                    description: "key 的解释方式；按调用方限流使用 var + consumer_name。"),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 503),
                Enum("policy", ["local", "redis", "redis-cluster"], defaultValue: "local"),
                Boolean("only_use_default_delay", defaultValue: false),
                Boolean("allow_degradation", defaultValue: false),
                Text("rejected_msg"),
                JsonArrayField("rules", description: "多组连接限制规则；与 conn/burst 互斥。"),
                ..RedisFields,
                ..RedisClusterFields,
                When(
                    Integer("key_ttl", min: 1, defaultValue: 3600),
                    "policy",
                    "redis",
                    "redis-cluster"),
            ],
            // stream 子系统的 limit-conn 字段集不同，按探测到的 stream schema 驱动，避免暴露 HTTP-only 字段。
            positions:
            [
                PluginPositions.Route, PluginPositions.Global, PluginPositions.ConsumerGroup,
            ]),
        Row(
            "limit-count",
            "请求计数限制",
            "在时间窗口内限制请求数。",
            [
                NumberOrVariable("count", min: 1, description: "普通模式必填；使用 rules 时可省略。"),
                NumberOrVariable("time_window", min: 1, description: "窗口秒数；使用 rules 时可省略。"),
                Text("key", defaultValue: "remote_addr", description: "计数键变量。"),
                Enum(
                    "key_type",
                    ["var", "var_combination", "constant"],
                    defaultValue: "var",
                    description: "key 的解释方式；按调用方限流使用 var + consumer_name。"),
                Enum(
                    "policy",
                    ["local", "redis", "redis-cluster", "redis-sentinel"],
                    defaultValue: "local"),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 503),
                Boolean("show_limit_quota_header", defaultValue: true),
                Enum("window_type", ["fixed", "sliding"], defaultValue: "fixed"),
                Boolean("allow_degradation", defaultValue: false),
                Text("rejected_msg"),
                JsonArrayField("rules", description: "多组计数规则；与 count/time_window 互斥。"),
                Text("group", description: "共享计数所用的分组名。"),
                Integer("sync_interval", min: 1),
                ..RedisFields,
                ..RedisClusterFields,
                ..RedisSentinelFields,
            ]),
        Row(
            "cors",
            "跨域",
            "为路由添加 CORS 响应头；启用时自动补 OPTIONS。",
            [
                Text("allow_origins", defaultValue: "*", description: "逗号分隔；* 表示全部。"),
                Text("allow_methods", defaultValue: "*"),
                Text("allow_headers", defaultValue: "*"),
                Text("expose_headers"),
                Integer("max_age", defaultValue: 5, description: "-1 表示不缓存。"),
                Boolean("allow_credential", defaultValue: false),
                StringList("allow_origins_by_regex", description: "按正则放行的 Origin。"),
                StringList("allow_origins_by_metadata", description: "引用插件元数据中的 Origin。"),
                Text("timing_allow_origins", description: "允许读取 Timing 信息的 Origin。"),
                StringList("timing_allow_origins_by_regex"),
            ],
            positions: [PluginPositions.Route]),
        Row(
            "api-breaker",
            "熔断",
            "按上游错误率自动熔断。",
            [
                Integer("break_response_code", required: true, min: 200, max: 599),
                Integer("max_breaker_sec", min: 3, defaultValue: 300),
                IntList("unhealthy.http_statuses", description: "视为不健康的状态码。"),
                Integer("unhealthy.failures", min: 1, defaultValue: 3),
                IntList("healthy.http_statuses", description: "视为健康的状态码。"),
                Integer("healthy.successes", min: 1, defaultValue: 3),
                Text("break_response_body"),
                JsonArrayField("break_response_headers", description: "[{key, value}] 形式的熔断响应头。"),
            ]),
        Row(
            "proxy-rewrite",
            "路径与请求头改写",
            "改写上游路径、Host 与请求头；Authorization 与 X-Cardo-Route-Id 的系统剥离不可覆盖。",
            [
                Text("uri"),
                Text("host"),
                Enum(
                    "method",
                    [
                        "OPTIONS", "PROPFIND", "LOCK", "UNLOCK", "PATCH", "TRACE", "GET",
                        "HEAD", "POST", "PUT", "DELETE", "MKCOL", "COPY", "MOVE",
                    ]),
                Headers("headers.set"),
                Headers("headers.add"),
                StringList("headers.remove"),
                StringList("regex_uri"),
                Boolean("use_real_request_uri_unsafe", false, "使用原始请求 URI；APISIX 标记为不安全。"),
            ],
            positions: [PluginPositions.Route]),
        Row(
            "response-rewrite",
            "响应改写",
            "改写响应状态码、响应头与响应体。",
            [
                Integer("status_code", min: 200, max: 598),
                Text("body"),
                Boolean("body_base64", defaultValue: false),
                Headers("headers.set"),
                StringList("headers.add", description: "形如 Name: value 的响应头。"),
                StringList("headers.remove"),
                Integer("max_resp_body_size", min: 1, defaultValue: 67108864),
                JsonObjectField("vars", description: "复杂的响应变量条件。"),
                JsonArrayField("filters", description: "正则替换过滤器。"),
            ]),
        Row(
            "redirect",
            "重定向",
            "按 URI 或正则重定向。",
            [
                Text("uri"),
                StringList("regex_uri", description: "正则与目标成对出现。"),
                Boolean("http_to_https", defaultValue: false),
                Integer("ret_code", min: 200, defaultValue: 302),
                Boolean("encode_uri", defaultValue: false),
                Boolean("append_query_string", defaultValue: false),
            ]),
        Row(
            "ip-restriction",
            "IP 访问控制",
            "按来源地址白名单或黑名单放行。",
            [
                StringList("whitelist", description: "IP 或 CIDR。"),
                StringList("blacklist", description: "IP 或 CIDR。"),
                Integer("response_code", min: 200, max: 599, defaultValue: 403),
                Text("message"),
            ],
            positions: [PluginPositions.Route, PluginPositions.Global, PluginPositions.ConsumerGroup, PluginPositions.Stream]),
        Row(
            "ua-restriction",
            "User-Agent 访问控制",
            "按 User-Agent 白名单或黑名单放行。",
            [
                StringList("allowlist"),
                StringList("denylist"),
                Boolean("bypass_missing", defaultValue: false),
                Text("message"),
            ]),
        Row(
            "referer-restriction",
            "Referer 访问控制",
            "按 Referer 白名单或黑名单放行。",
            [
                StringList("whitelist"),
                StringList("blacklist"),
                Boolean("bypass_missing", defaultValue: false),
                Text("message"),
            ]),
        Row(
            "csrf",
            "CSRF 防护",
            "校验 CSRF 令牌；key 按密钥字段处理。",
            [
                Text("key", required: true, description: "令牌签名密钥，至少 32 字符。"),
                Integer("expires", min: 1, defaultValue: 7200),
                Text("name", defaultValue: "apisix-csrf-token"),
            ]),
        Row(
            "uri-blocker",
            "URI 拦截",
            "按正则拦截请求 URI。",
            [
                StringList("block_rules", required: true),
                Boolean("case_insensitive", defaultValue: false),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 403),
                Text("rejected_msg"),
            ]),
        Row(
            "request-validation",
            "请求校验",
            "用 JSON Schema 校验请求头与请求体。",
            [
                Json("header_schema"),
                Json("body_schema"),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 400),
                Integer("max_req_body_size", min: 1),
                Text("rejected_msg"),
            ]),
        Row(
            "mocking",
            "Mock 响应",
            "直接返回示例响应，不访问上游。",
            [
                Text("response_example"),
                Json("response_schema"),
                Integer("response_status", min: 100, max: 599, defaultValue: 200),
                Text("content_type", defaultValue: "application/json;charset=utf8"),
                Integer("delay", min: 0, defaultValue: 0),
                Boolean("with_mock_header", defaultValue: true),
                JsonObjectField("response_headers", description: "响应头映射，值可为字符串或数字。"),
            ]),
        Row(
            "proxy-cache",
            "响应缓存",
            "按缓存键缓存上游响应。",
            [
                Text("cache_zone", defaultValue: "disk_cache_one"),
                Enum("cache_strategy", ["disk", "memory"], defaultValue: "disk"),
                Integer("cache_ttl", min: 1, defaultValue: 300),
                StringList("cache_method"),
                IntList("cache_http_status"),
                StringList("cache_key"),
                Boolean("cache_control", defaultValue: false),
                Boolean("hide_cache_headers", defaultValue: false),
                Boolean("cache_set_cookie", defaultValue: false),
                Boolean("consumer_isolation", defaultValue: true),
                Integer("max_resp_body_size", min: 1, defaultValue: 67108864),
                StringList("cache_bypass", description: "命中这些变量时跳过缓存。"),
                StringList("no_cache", description: "命中这些变量时不缓存响应。"),
            ]),
        Row(
            "gzip",
            "Gzip 压缩",
            "按内容类型压缩响应。",
            [
                StringListOrWildcard("types", description: "压缩的内容类型；* 表示全部。"),
                Integer("comp_level", min: 1, max: 9, defaultValue: 1),
                Number("http_version", description: "1.0 或 1.1。"),
                Integer("min_length", min: 1, defaultValue: 20),
                Json("buffers"),
                Boolean("vary"),
            ]),
        Row(
            "request-id",
            "请求 ID",
            "为请求生成 ID，可选择写回响应头。",
            [
                Text("header_name", defaultValue: "X-Request-Id"),
                Boolean("include_in_response", defaultValue: true),
                Enum(
                    "algorithm",
                    ["uuid", "nanoid", "range_id", "ksuid", "uuidv7"],
                    defaultValue: "uuid"),
                Json("range_id"),
            ]),
        Row(
            "prometheus",
            "Prometheus 指标",
            "暴露该路由的 Prometheus 指标。",
            [Boolean("prefer_name", defaultValue: false)]),
        Row(
            "fault-injection",
            "故障注入",
            "按条件注入延迟或中止。",
            [
                Json("abort"),
                Json("delay"),
            ],
            positions: [PluginPositions.Route]),
        Row(
            "client-control",
            "客户端控制",
            "限制请求体大小。",
            [Integer("max_body_size", min: 1)]),
        Row(
            "real-ip",
            "真实 IP",
            "从代理头还原客户端地址。",
            [
                Text("source", required: true),
                StringList("trusted_addresses"),
                Boolean("recursive", defaultValue: false),
            ]),
        Row(
            "proxy-mirror",
            "流量镜像",
            "把请求复制到镜像主机。",
            [
                Text("host", required: true),
                Text("path"),
                Enum("path_concat_mode", ["replace", "prefix"], defaultValue: "replace"),
                Number("sample_ratio", min: 0, max: 1, defaultValue: 1),
            ]),
        Row(
            "data-mask",
            "数据脱敏",
            "对请求中的敏感字段脱敏。",
            [
                Json("request"),
                Integer("max_body_size", min: 1),
                Integer("max_req_post_args", min: 1),
            ]),
    ];

    private static readonly IReadOnlyDictionary<string, PluginDefinition> ByName =
        Plugins.ToDictionary(x => x.Name, StringComparer.Ordinal);

    public static PluginDefinition? Find(string name) => ByName.GetValueOrDefault(name);

    public static PluginCatalogResponse ToResponse()
        => new(Plugins.Select(x => ToDefinitionResponse(x)).ToList());

    /// <summary>类型化目录响应；传入部署 schema 时补齐 encrypt_fields 与 metadata 标记。</summary>
    public static PluginDefinitionResponse ToDefinitionResponse(
        PluginDefinition plugin,
        System.Text.Json.Nodes.JsonObject? schema = null,
        bool? hasMetadataSchema = null,
        bool available = true,
        bool trusted = false,
        string? warning = null,
        string source = "typed",
        bool overridden = false,
        string? authPlane = null,
        string? generatedBy = null,
        string? requiresCredentialType = null)
        => new(
            plugin.Name,
            plugin.DisplayName,
            plugin.Description,
            plugin.Fields.Select(field => new PluginFieldResponse(
                field.Name,
                field.Type,
                field.Required,
                field.Description,
                field.EnumValues,
                field.Min,
                field.Max,
                field.Default,
                field.DependsOn,
                field.DependsOnValues)).ToList(),
            plugin.Positions,
            plugin.RequiresConsumer,
            plugin.RequiresApiKeyAuth,
            plugin.RequiredUpstreamScheme,
            hasMetadataSchema ?? plugin.HasMetadataSchema,
            PluginFormModes.Typed,
            PluginSupport.EncryptFields(plugin.Name, schema),
            available,
            trusted,
            warning,
            source,
            overridden,
            authPlane,
            generatedBy,
            requiresCredentialType);

    private static PluginDefinition Row(
        string name,
        string displayName,
        string description,
        IReadOnlyList<PluginField> fields,
        IReadOnlyList<string>? positions = null,
        bool requiresConsumer = false,
        bool requiresApiKeyAuth = false,
        string? requiredUpstreamScheme = null,
        bool hasMetadataSchema = false)
        => new(
            name,
            displayName,
            description,
            fields,
            positions ?? [PluginPositions.Route, PluginPositions.Global, PluginPositions.ConsumerGroup],
            requiresConsumer,
            requiresApiKeyAuth,
            requiredUpstreamScheme,
            hasMetadataSchema);

    private static PluginField Number(
        string name,
        bool required = false,
        double? min = null,
        double? max = null,
        double? defaultValue = null,
        string? description = null)
        => new(name, PluginFieldTypes.Number, required, description, null, min, max, defaultValue);

    private static PluginField NumberOrVariable(
        string name,
        bool required = false,
        double? min = null,
        double? max = null,
        string? description = null)
        => new(
            name,
            PluginFieldTypes.NumberOrVariable,
            required,
            description,
            null,
            min,
            max,
            null);

    private static PluginField Integer(
        string name,
        bool required = false,
        double? min = null,
        double? max = null,
        int? defaultValue = null,
        string? description = null)
        => new(name, PluginFieldTypes.Integer, required, description, null, min, max, defaultValue);

    private static PluginField Boolean(string name, bool? defaultValue = null, string? description = null)
        => new(name, PluginFieldTypes.Boolean, false, description, null, null, null, defaultValue);

    private static PluginField Text(
        string name,
        bool required = false,
        string? defaultValue = null,
        string? description = null)
        => new(name, PluginFieldTypes.Text, required, description, null, null, null, defaultValue);

    private static PluginField Enum(
        string name,
        IReadOnlyList<string> values,
        bool required = false,
        string? defaultValue = null,
        string? description = null)
        => new(name, PluginFieldTypes.Enum, required, description, values, null, null, defaultValue);

    private static PluginField StringList(
        string name,
        bool required = false,
        string? description = null)
        => new(name, PluginFieldTypes.StringList, required, description, null, null, null, null);

    private static PluginField StringListOrWildcard(
        string name,
        string? description = null)
        => new(
            name,
            PluginFieldTypes.StringListOrWildcard,
            false,
            description,
            null,
            null,
            null,
            null);

    private static PluginField IntList(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.IntList, required, description, null, null, null, null);

    private static PluginField Headers(string name, string? description = null)
        => new(name, PluginFieldTypes.Headers, false, description, null, null, null, null);

    private static PluginField Json(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.Json, required, description, null, null, null, null);

    private static PluginField JsonArrayField(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.JsonArray, required, description, null, null, null, null);

    private static PluginField JsonObjectField(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.JsonObject, required, description, null, null, null, null);

    /// <summary>字段只在另一个字段取指定值时显示；服务端仍由 APISIX schema 校验条件必填。</summary>
    private static PluginField When(PluginField field, string dependsOn, params string[] values)
        => field with { DependsOn = dependsOn, DependsOnValues = values };
}

public static class PluginPositions
{
    public const string Route = "route";
    public const string Global = "global";
    public const string ConsumerGroup = "consumer_group";
    public const string Stream = "stream";
}

public static class PluginFormModes
{
    public const string Typed = "typed";
    public const string Schema = "schema";
    public const string ReadOnly = "readonly";
}

public sealed record PluginDefinition(
    string Name,
    string DisplayName,
    string Description,
    IReadOnlyList<PluginField> Fields,
    IReadOnlyList<string> Positions,
    bool RequiresConsumer,
    bool RequiresApiKeyAuth,
    string? RequiredUpstreamScheme,
    bool HasMetadataSchema);

public sealed record PluginField(
    string Name,
    string Type,
    bool Required,
    string? Description,
    IReadOnlyList<string>? EnumValues,
    double? Min,
    double? Max,
    object? Default,
    string? DependsOn = null,
    IReadOnlyList<string>? DependsOnValues = null);
