using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

public static partial class PluginCatalog
{
    private static PluginDefinition[] TrafficPlugins =>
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
    ];
}
