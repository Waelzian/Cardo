using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

public static partial class PluginCatalog
{
    private static PluginDefinition[] PolicyPlugins =>
    [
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
}
