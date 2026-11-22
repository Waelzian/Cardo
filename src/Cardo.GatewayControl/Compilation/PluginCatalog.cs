using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 类型化插件目录：约 24 个高频插件由我们定义字段、类型、枚举与安全默认值。
/// 复杂嵌套字段用 json 类型保留原始对象，但仍受服务端基础校验与 APISIX schema 兜底。
/// </summary>
public static class PluginCatalog
{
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
                Integer("rejected_code", min: 200, max: 599, defaultValue: 503),
                Boolean("nodelay", defaultValue: false),
                Enum("policy", ["local", "redis", "redis-cluster"], defaultValue: "local"),
                Boolean("allow_degradation", defaultValue: false),
                Text("rejected_msg"),
            ]),
        Row(
            "limit-conn",
            "并发连接限制",
            "限制单键的并发连接数。",
            [
                Integer("conn", required: true, min: 1),
                Integer("burst", min: 0, defaultValue: 0),
                Number("default_conn_delay", min: 0, defaultValue: 0.1),
                Text("key", required: true, description: "连接键变量，例如 remote_addr。"),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 503),
                Enum("policy", ["local", "redis", "redis-cluster"], defaultValue: "local"),
                Boolean("only_use_default_delay", defaultValue: false),
                Boolean("allow_degradation", defaultValue: false),
                Text("rejected_msg"),
            ]),
        Row(
            "limit-count",
            "请求计数限制",
            "在时间窗口内限制请求数。",
            [
                Integer("count", required: true, min: 1),
                Integer("time_window", required: true, min: 1, description: "窗口秒数。"),
                Text("key", defaultValue: "remote_addr", description: "计数键变量。"),
                Enum(
                    "policy",
                    ["local", "redis", "redis-cluster", "redis-sentinel"],
                    defaultValue: "local"),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 503),
                Boolean("show_limit_quota_header", defaultValue: true),
                Enum("window_type", ["fixed", "sliding"], defaultValue: "fixed"),
                Boolean("allow_degradation", defaultValue: false),
                Text("rejected_msg"),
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
                Integer("max_age", min: 0, defaultValue: 5),
                Boolean("allow_credential", defaultValue: false),
            ],
            positions: [PluginPositions.Route]),
        Row(
            "api-breaker",
            "熔断",
            "按上游错误率自动熔断。",
            [
                Integer("break_response_code", required: true, min: 200, max: 599),
                Integer("max_breaker_sec", min: 1, defaultValue: 300),
                IntList("unhealthy.http_statuses", description: "视为不健康的状态码。"),
                Integer("unhealthy.failures", min: 1, defaultValue: 3),
                IntList("healthy.http_statuses", description: "视为健康的状态码。"),
                Integer("healthy.successes", min: 1, defaultValue: 3),
                Text("break_response_body"),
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
            ]),
        Row(
            "response-rewrite",
            "响应改写",
            "改写响应状态码、响应头与响应体。",
            [
                Integer("status_code", min: 200, max: 599),
                Text("body"),
                Boolean("body_base64", defaultValue: false),
                Headers("headers.set"),
                Headers("headers.add"),
                StringList("headers.remove"),
                Json("vars", description: "复杂的响应变量条件。"),
                Json("filters", description: "正则替换过滤器。"),
            ]),
        Row(
            "redirect",
            "重定向",
            "按 URI 或正则重定向。",
            [
                Text("uri"),
                StringList("regex_uri", description: "正则与目标成对出现。"),
                Boolean("http_to_https", defaultValue: false),
                Integer("ret_code", min: 300, max: 399, defaultValue: 302),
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
                Integer("response_status", min: 200, max: 599, defaultValue: 200),
                Text("content_type", defaultValue: "application/json;charset=utf8"),
                Integer("delay", min: 0, defaultValue: 0),
                Boolean("with_mock_header", defaultValue: true),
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
            ]),
        Row(
            "gzip",
            "Gzip 压缩",
            "按内容类型压缩响应。",
            [
                StringList("types"),
                Integer("comp_level", min: 1, max: 9, defaultValue: 1),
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
        => new(Plugins.Select(ToDefinitionResponse).ToList());

    public static PluginDefinitionResponse ToDefinitionResponse(PluginDefinition plugin)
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
                field.Default)).ToList(),
            plugin.Positions,
            plugin.RequiresConsumer,
            plugin.RequiresApiKeyAuth,
            plugin.RequiredUpstreamScheme,
            plugin.HasMetadataSchema,
            PluginFormModes.Typed);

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

    private static PluginField IntList(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.IntList, required, description, null, null, null, null);

    private static PluginField Headers(string name, string? description = null)
        => new(name, PluginFieldTypes.Headers, false, description, null, null, null, null);

    private static PluginField Json(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.Json, required, description, null, null, null, null);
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
    object? Default);
