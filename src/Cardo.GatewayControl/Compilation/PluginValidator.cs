using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

public sealed record PluginValidationContext(
    string Position,
    bool ApiKeyProtection,
    string? UpstreamScheme,
    IReadOnlyDictionary<string, JsonObject> Schemas,
    PluginPolicySnapshot? Policy = null,
    string Plane = RouteAuthPlanes.None);

/// <summary>
/// 插件配置的保存期校验：位置、拒绝清单、类型化字段、schema 驱动插件的基础类型/必填，
/// 以及 api_key 路由的 consumer 依赖。编译与发布预检再做 APISIX schema 兜底。
/// </summary>
public static partial class PluginValidator
{
    private static readonly string[] ReservedHeaders = ["authorization", "x-cardo-route-id"];

    /// <summary>类型化插件文本字段上限；防止超大 header/script 进入 APISIX 配置。</summary>
    private const int MaxTextLength = 8192;

    public static JsonObject ValidateAndNormalize(
        string? pluginsJson,
        PluginValidationContext context)
    {
        JsonNode? node;

        try
        {
            node = string.IsNullOrWhiteSpace(pluginsJson) ? new JsonObject() : JsonNode.Parse(pluginsJson);
        }
        catch (JsonException)
        {
            throw Invalid("plugins 必须是合法的 JSON 对象。");
        }

        if (node is not JsonObject root)
        {
            throw Invalid("plugins 必须是 JSON 对象。");
        }

        var normalized = new JsonObject();

        foreach (var pair in root)
        {
            var name = pair.Key;

            if (name == "_meta")
            {
                throw Invalid("插件元数据 _meta 不开放配置。");
            }

            PluginSupport.EnsurePosition(name, context.Position, context.Policy, context.Plane);

            if (pair.Value is not JsonObject instance)
            {
                throw InvalidPlugin(name, $"插件 {name} 的配置必须是 JSON 对象。");
            }

            if (instance["_meta"] is not null)
            {
                throw InvalidPlugin(name, $"插件 {name} 的 _meta 不开放配置。");
            }

            var typed = PluginCatalog.Find(name);
            JsonObject value;

            // stream 位置同名插件可能使用不同的 schema/字段集；类型化定义不支持该位置时按 schema 驱动。
            if (typed is not null && typed.Positions.Contains(context.Position, StringComparer.Ordinal))
            {
                var leaves = Flatten(name, instance, typed);
                ValidateFields(name, typed, leaves, context, instance);
                ValidateConsumerKey(name, leaves, context);
                value = Expand(name, instance, typed);
            }
            else
            {
                // 非类型化插件完全依赖探测到的 schema 识别 encrypt_fields；
                // 没有 schema 时保存或发布都会把密钥明文写进快照/观测，必须拒绝。
                if (!context.Schemas.ContainsKey(name))
                {
                    throw InvalidPlugin(
                        name,
                        $"插件 {name} 尚未探测到 schema，无法确认密钥字段；请先探测插件目录再保存。");
                }

                value = (JsonObject)instance.DeepClone();
            }

            // 探测到 schema 时始终校验最终配置：条件必填（if/then/else）与类型约束
            // 在保存期就暴露，而不是等发布预检或 APISIX apply 才失败。
            if (context.Schemas.TryGetValue(name, out var schema))
            {
                JsonSchemaLite.Validate(name, value, schema);
            }

            ValidateRegexFields(name, value);

            if (PluginSupport.RequiresConsumer(name) && context.ApiKeyProtection
                && name == "consumer-restriction")
            {
                throw InvalidPlugin(name, "消费者绑定由路由的 api_key 保护类型生成，不能手工配置 consumer-restriction。");
            }

            if (PluginSupport.RequiresApiKeyAuth(name)
                && !context.ApiKeyProtection
                && !RouteAuthPlanes.IsNative(context.Plane))
            {
                throw InvalidPlugin(name, $"插件 {name} 依赖消费者身份，只能用于 api_key 或原生认证路由。");
            }

            var requiredScheme = PluginSupport.RequiredUpstreamScheme(name);
            if (requiredScheme is not null
                && !string.Equals(context.UpstreamScheme, requiredScheme, StringComparison.Ordinal)
                && !(requiredScheme == "ws"
                     && context.UpstreamScheme is "ws" or "wss"))
            {
                throw InvalidPlugin(name, $"插件 {name} 要求上游 scheme 为 {requiredScheme}。");
            }

            normalized[name] = value;
        }

        return normalized;
    }

    /// <summary>插件正则字段复用路由正则的 ReDoS 门槛，避免保存后才由 APISIX 拒绝。</summary>
    private static void ValidateRegexFields(string pluginName, JsonObject value)
    {
        switch (pluginName)
        {
            case "uri-blocker":
                ValidateStringArray(value["block_rules"]);
                break;
            case "proxy-rewrite":
            case "redirect":
                ValidateRegexPairs(value["regex_uri"]);
                break;
            case "response-rewrite":
                if (value["filters"] is JsonArray filters)
                {
                    foreach (var filter in filters.OfType<JsonObject>())
                    {
                        ValidateRegex(filter["regex"]);
                    }
                }

                break;
            case "cors":
                ValidateStringArray(value["allow_origins_by_regex"]);
                ValidateStringArray(value["timing_allow_origins_by_regex"]);
                break;
        }
    }

    private static void ValidateStringArray(JsonNode? node)
    {
        if (node is not JsonArray array)
        {
            return;
        }

        foreach (var item in array)
        {
            ValidateRegex(item);
        }
    }

    private static void ValidateRegexPairs(JsonNode? node)
    {
        if (node is not JsonArray array)
        {
            return;
        }

        // regex_uri 为 [pattern, replacement, pattern, replacement, ...]。
        for (var i = 0; i < array.Count; i += 2)
        {
            ValidateRegex(array[i]);
        }
    }

    private static void ValidateRegex(JsonNode? node)
    {
        if (node is not JsonValue value || !value.TryGetValue<string>(out var pattern))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(pattern))
        {
            RouteExpression.ValidateRegex(pattern);
        }
    }

    /// <summary>把点路径字段展开成 APISIX 需要的嵌套结构；只展开目录内已知字段。</summary>
    public static JsonObject Expand(JsonObject plugins)
    {
        var expanded = new JsonObject();

        foreach (var pair in plugins)
        {
            if (pair.Value is not JsonObject instance)
            {
                continue;
            }

            var definition = PluginCatalog.Find(pair.Key);
            expanded[pair.Key] = definition is null
                ? instance.DeepClone()
                : Expand(pair.Key, instance, definition);
        }

        return expanded;
    }

    public static IReadOnlyList<string> Names(JsonObject plugins)
        => plugins.Select(x => x.Key).ToList();

    /// <summary>目录外字段路径；json/headers 类型字段的内部键不参与比较。</summary>
    public static IReadOnlyList<string> UnknownFields(string pluginName, JsonObject instance)
    {
        var definition = PluginCatalog.Find(pluginName);

        if (definition is null)
        {
            return [];
        }

        return Flatten(pluginName, instance, definition).Keys
            .Where(path => definition.Fields.All(field => field.Name != path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();
    }

    private static BusinessErrorException Invalid(string message)
        => BusinessErrorException.Invalid("invalid_plugin", message);
}
