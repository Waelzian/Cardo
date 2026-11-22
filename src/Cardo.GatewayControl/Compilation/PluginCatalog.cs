using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 受控插件目录：第一版 8 个插件，字段与前端表单、服务端校验共用同一份定义。
/// forward-auth 由保护类型生成，不进入目录；健康检查/超时/重试属于上游集群字段。
/// </summary>
public static class PluginCatalog
{
    public static readonly IReadOnlyList<PluginDefinition> Plugins =
    [
        new(
            "limit-req",
            "请求速率限制",
            "按客户端地址或请求头做漏桶限速。",
            [
                Number("rate", required: true, min: 1, description: "每秒允许的请求数。"),
                Number("burst", required: true, min: 0, description: "允许的突发请求数。"),
                Enum("key_type", ["remote_addr", "header"], defaultValue: "remote_addr", description: "限速键来源。"),
                Text("key", description: "key_type=header 时使用的请求头名称。"),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 503, description: "被限速时返回的状态码。"),
                Boolean("nodelay", defaultValue: false, description: "是否不延迟突发请求。"),
            ]),
        new(
            "limit-conn",
            "并发连接限制",
            "限制单键的并发连接数。",
            [
                Integer("conn", required: true, min: 1, description: "允许的并发连接数。"),
                Integer("burst", required: true, min: 0, description: "允许的额外突发连接数。"),
                Number("default_conn_delay", required: true, min: 0, description: "超出连接数时的延迟秒数。"),
                Enum("key_type", ["remote_addr", "header"], defaultValue: "remote_addr", description: "连接键来源。"),
                Text("key", description: "key_type=header 时使用的请求头名称。"),
                Integer("rejected_code", min: 200, max: 599, defaultValue: 503, description: "被拒绝时返回的状态码。"),
            ]),
        new(
            "cors",
            "跨域",
            "为路由添加 CORS 响应头。",
            [
                StringList("allow_origins", description: "允许的来源；* 表示全部。"),
                StringList("allow_methods", description: "允许的方法。"),
                StringList("allow_headers", description: "允许的请求头。"),
                StringList("expose_headers", description: "暴露给浏览器的响应头。"),
                Integer("max_age", required: true, min: 0, defaultValue: 5, description: "预检缓存秒数。"),
                Boolean("allow_credential", defaultValue: false, description: "是否允许携带凭证。"),
            ]),
        new(
            "api-breaker",
            "熔断",
            "按上游错误率自动熔断。",
            [
                Integer("break_response_code", required: true, min: 200, max: 599, description: "熔断期间返回的状态码。"),
                Integer("max_breaker_sec", required: true, min: 1, description: "最长熔断秒数。"),
                IntList("unhealthy.http_statuses", description: "视为不健康的状态码。"),
                Integer("unhealthy.failures", required: true, min: 1, defaultValue: 3, description: "连续失败次数阈值。"),
                IntList("healthy.http_statuses", description: "视为健康的状态码。"),
                Integer("healthy.successes", required: true, min: 1, defaultValue: 2, description: "恢复所需的成功次数。"),
            ]),
        new(
            "proxy-rewrite",
            "路径与请求头改写",
            "改写上游路径、Host 与请求头。Authorization 与 X-Cardo-Route-Id 的系统剥离不可覆盖。",
            [
                Text("uri", description: "改写后的上游路径。"),
                Text("host", description: "改写后的 Host。"),
                Headers("headers.set", description: "覆盖请求头。"),
                Headers("headers.add", description: "追加请求头。"),
                StringList("headers.remove", description: "删除请求头。"),
            ]),
        new(
            "prometheus",
            "Prometheus 指标",
            "暴露该路由的 Prometheus 指标。",
            [
                Boolean("prefer_name", defaultValue: false, description: "指标标签优先使用路由名称。"),
            ]),
        new(
            "opentelemetry",
            "OpenTelemetry 链路",
            "为该路由开启链路追踪；实际导出在 M4 验证。",
            [
                Enum(
                    "sampler.name",
                    ["always_on", "always_off", "trace_id_ratio", "parent_base"],
                    defaultValue: "always_off",
                    description: "采样器。"),
                Number("sampler.options.ratio", min: 0, max: 1, description: "trace_id_ratio 的采样比例。"),
            ]),
        new(
            "request-id",
            "请求 ID",
            "为请求生成 ID，可选择写回响应头。",
            [
                Text("header_name", defaultValue: "X-Request-Id", description: "请求 ID 头名称。"),
                Boolean("include_in_response", defaultValue: true, description: "是否写入响应头。"),
                Enum("algorithm", ["uuid", "counter", "range_id"], defaultValue: "uuid", description: "ID 生成算法。"),
            ]),
    ];

    private static readonly IReadOnlyDictionary<string, PluginDefinition> ByName =
        Plugins.ToDictionary(x => x.Name, StringComparer.Ordinal);

    public static PluginDefinition? Find(string name) => ByName.GetValueOrDefault(name);

    public static PluginCatalogResponse ToResponse()
        => new(Plugins.Select(plugin => new PluginDefinitionResponse(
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
                field.Default)).ToList())).ToList());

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

    private static PluginField StringList(string name, string? description = null)
        => new(name, PluginFieldTypes.StringList, false, description, null, null, null, null);

    private static PluginField IntList(string name, string? description = null)
        => new(name, PluginFieldTypes.IntList, false, description, null, null, null, null);

    private static PluginField Headers(string name, string? description = null)
        => new(name, PluginFieldTypes.Headers, false, description, null, null, null, null);
}

public sealed record PluginDefinition(
    string Name,
    string DisplayName,
    string Description,
    IReadOnlyList<PluginField> Fields);

public sealed record PluginField(
    string Name,
    string Type,
    bool Required,
    string? Description,
    IReadOnlyList<string>? EnumValues,
    double? Min,
    double? Max,
    object? Default);
