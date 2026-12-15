using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

public static partial class PluginValidator
{
    private static BusinessErrorException InvalidField(string pluginName, string field, string message)
        => BusinessErrorException.InvalidField("invalid_plugin", FieldKey(pluginName, field), message);

    private static BusinessErrorException InvalidPlugin(string pluginName, string message)
        => BusinessErrorException.InvalidField("invalid_plugin", pluginName, message);

    private static string FieldKey(string pluginName, string field)
        => field.Length == 0 ? pluginName : $"{pluginName}.{field}";

    private static JsonObject Expand(string pluginName, JsonObject instance, PluginDefinition definition)
    {
        var pluginObject = new JsonObject();

        foreach (var leaf in Flatten(pluginName, instance, definition))
        {
            SetPath(pluginObject, leaf.Key, leaf.Value?.DeepClone());
        }

        return pluginObject;
    }

    private static Dictionary<string, JsonNode?> Flatten(
        string pluginName,
        JsonObject instance,
        PluginDefinition definition)
    {
        var leaves = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        Flatten("", instance, definition, leaves);
        return leaves;
    }

    private static void Flatten(
        string prefix,
        JsonObject instance,
        PluginDefinition definition,
        Dictionary<string, JsonNode?> leaves)
    {
        foreach (var pair in instance)
        {
            var path = prefix.Length == 0 ? pair.Key : $"{prefix}.{pair.Key}";
            var field = definition.Fields.FirstOrDefault(x => x.Name == path);

            if (field?.Type is PluginFieldTypes.Headers or PluginFieldTypes.Json)
            {
                leaves[path] = pair.Value;
                continue;
            }

            if (pair.Value is JsonObject child)
            {
                Flatten(path, child, definition, leaves);
                continue;
            }

            leaves[path] = pair.Value;
        }
    }

    /// <summary>
    /// 目录内字段按类型化规则校验；目录外字段在探测到部署 schema 时交给 APISIX schema，
    /// 让 JSON 模式成为真正逃生口；未探测时拒绝目录外字段。
    /// </summary>
    private static void ValidateFields(
        string pluginName,
        PluginDefinition definition,
        IReadOnlyDictionary<string, JsonNode?> leaves,
        PluginValidationContext context,
        JsonObject instance)
    {
        var unknown = new List<string>();

        foreach (var leaf in leaves)
        {
            var field = definition.Fields.FirstOrDefault(x => x.Name == leaf.Key);

            if (field is null)
            {
                unknown.Add(leaf.Key);
                continue;
            }

            ValidateValue(pluginName, field, leaf.Value);
        }

        foreach (var field in definition.Fields.Where(x => x.Required))
        {
            if (!leaves.TryGetValue(field.Name, out var value) || IsEmpty(value))
            {
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 不能为空。");
            }
        }

        if (unknown.Count == 0)
        {
            return;
        }

        if (!context.Schemas.ContainsKey(pluginName))
        {
            var message = $"插件 {pluginName} 的字段 {string.Join("、", unknown)} 不在面板目录内；请先探测插件目录后再保存。";
            throw BusinessErrorException.Invalid(
                "invalid_plugin",
                message,
                unknown.ToDictionary(
                    key => FieldKey(pluginName, key),
                    _ => new[] { message }));
        }

        // schema 存在时由 ValidateAndNormalize 统一做最终校验（含 if/then/else），这里不重复。
    }

    /// <summary>按调用方限流的写法只对 api_key 路由有效：key_type=var + key=consumer_name。</summary>
    private static void ValidateConsumerKey(
        string pluginName,
        IReadOnlyDictionary<string, JsonNode?> leaves,
        PluginValidationContext context)
    {
        if (!PluginSupport.SupportsConsumerKey(pluginName)
            || !TryGetString(leaves, "key", out var key)
            || key != "consumer_name")
        {
            return;
        }

        if (!context.ApiKeyProtection && !RouteAuthPlanes.IsNative(context.Plane))
        {
            throw InvalidField(pluginName, "key", $"插件 {pluginName} 的 key=consumer_name 只能用于 api_key 或原生认证路由。");
        }

        if (TryGetString(leaves, "key_type", out var keyType) && keyType != "var")
        {
            throw InvalidField(pluginName, "key_type", $"插件 {pluginName} 使用 consumer_name 时 key_type 必须是 var。");
        }
    }

    private static bool TryGetString(
        IReadOnlyDictionary<string, JsonNode?> leaves,
        string name,
        out string? value)
    {
        value = null;

        return leaves.TryGetValue(name, out var node)
               && node is JsonValue json
               && json.TryGetValue<string>(out value);
    }

    private static void ValidateValue(string pluginName, PluginField field, JsonNode? value)
    {
        if (value is null)
        {
            if (field.Required)
            {
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 不能为空。");
            }

            return;
        }

        switch (field.Type)
        {
            case PluginFieldTypes.Number:
                ValidateNumber(pluginName, field, value);
                break;
            case PluginFieldTypes.NumberOrVariable:
                ValidateNumberOrVariable(pluginName, field, value);
                break;
            case PluginFieldTypes.Integer:
                ValidateInteger(pluginName, field, value);
                break;
            case PluginFieldTypes.Boolean:
                if (value is not JsonValue booleanValue || !booleanValue.TryGetValue<bool>(out _))
                {
                    throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是布尔值。");
                }

                break;
            case PluginFieldTypes.Text:
                ValidateText(pluginName, field, value);
                break;
            case PluginFieldTypes.Enum:
                var enumValue = value is JsonValue enumJson && enumJson.TryGetValue<string>(out var candidate)
                    ? candidate
                    : null;
                if (enumValue is null || field.EnumValues?.Contains(enumValue, StringComparer.Ordinal) != true)
                {
                    throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 取值不合法。");
                }

                break;
            case PluginFieldTypes.StringList:
                ValidateStringList(pluginName, field, value);
                break;
            case PluginFieldTypes.StringListOrWildcard:
                ValidateStringListOrWildcard(pluginName, field, value);
                break;
            case PluginFieldTypes.IntList:
                ValidateIntList(pluginName, field, value);
                break;
            case PluginFieldTypes.Headers:
                ValidateHeaders(pluginName, field, value);
                break;
            case PluginFieldTypes.Json:
                if (value is not JsonObject && value is not JsonArray)
                {
                    throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是 JSON 对象或数组。");
                }

                break;
            case PluginFieldTypes.JsonObject:
                if (value is not JsonObject)
                {
                    throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是 JSON 对象。");
                }

                break;
            case PluginFieldTypes.JsonArray:
                if (value is not JsonArray)
                {
                    throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是 JSON 数组。");
                }

                break;
            default:
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 类型未知。");
        }
    }

    private static bool IsEmpty(JsonNode? value)
        => value is null
           || (value is JsonValue jsonValue
               && jsonValue.TryGetValue<string>(out var text)
               && string.IsNullOrWhiteSpace(text));

    private static void SetPath(JsonObject root, string path, JsonNode? value)
    {
        var parts = path.Split('.');
        var current = root;

        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (current[parts[i]] is not JsonObject child)
            {
                child = new JsonObject();
                current[parts[i]] = child;
            }

            current = child;
        }

        current[parts[^1]] = value;
    }
}
