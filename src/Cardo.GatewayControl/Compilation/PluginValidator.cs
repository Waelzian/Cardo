using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 受控插件实例的保存期校验：只接受目录内插件与字段，拒绝未知键与冲突的请求头改写；
/// 编译时再按 APISIX 实际 schema 做兜底校验。
/// </summary>
public static class PluginValidator
{
    private static readonly string[] ReservedHeaders = ["authorization", "x-cardo-route-id"];

    public static JsonObject ValidateAndNormalize(string? pluginsJson)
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
            var definition = PluginCatalog.Find(pair.Key)
                             ?? throw Invalid($"未知插件 {pair.Key}。");

            if (pair.Value is not JsonObject instance)
            {
                throw Invalid($"插件 {pair.Key} 的配置必须是 JSON 对象。");
            }

            var leaves = Flatten(pair.Key, instance, definition);
            ValidateFields(pair.Key, definition, leaves);
            normalized[pair.Key] = instance.DeepClone();
        }

        return normalized;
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
            if (definition is null)
            {
                continue;
            }

            var pluginObject = new JsonObject();

            foreach (var leaf in Flatten(pair.Key, instance, definition))
            {
                SetPath(pluginObject, leaf.Key, leaf.Value?.DeepClone());
            }

            expanded[pair.Key] = pluginObject;
        }

        return expanded;
    }

    public static IReadOnlyList<string> Names(JsonObject plugins)
        => plugins.Select(x => x.Key).ToList();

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

            if (field?.Type == PluginFieldTypes.Headers)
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

    private static void ValidateFields(
        string pluginName,
        PluginDefinition definition,
        IReadOnlyDictionary<string, JsonNode?> leaves)
    {
        foreach (var leaf in leaves)
        {
            var field = definition.Fields.FirstOrDefault(x => x.Name == leaf.Key)
                        ?? throw Invalid($"插件 {pluginName} 不支持字段 {leaf.Key}。");

            ValidateValue(pluginName, field, leaf.Value);
        }

        foreach (var field in definition.Fields.Where(x => x.Required))
        {
            if (!leaves.TryGetValue(field.Name, out var value) || IsEmpty(value))
            {
                throw Invalid($"插件 {pluginName} 的字段 {field.Name} 不能为空。");
            }
        }

        if (leaves.TryGetValue("key_type", out var keyType)
            && keyType?.GetValue<string>() == "header"
            && !leaves.TryGetValue("key", out var key))
        {
            throw Invalid($"插件 {pluginName} 选择 header 时必须填写 key。");
        }
    }

    private static void ValidateValue(string pluginName, PluginField field, JsonNode? value)
    {
        if (value is null)
        {
            if (field.Required)
            {
                throw Invalid($"插件 {pluginName} 的字段 {field.Name} 不能为空。");
            }

            return;
        }

        switch (field.Type)
        {
            case PluginFieldTypes.Number:
                ValidateNumber(pluginName, field, value);
                break;
            case PluginFieldTypes.Integer:
                ValidateInteger(pluginName, field, value);
                break;
            case PluginFieldTypes.Boolean:
                if (value is not JsonValue booleanValue || !booleanValue.TryGetValue<bool>(out _))
                {
                    throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是布尔值。");
                }

                break;
            case PluginFieldTypes.Text:
                var text = value is JsonValue textValue && textValue.TryGetValue<string>(out var candidateText)
                    ? candidateText
                    : null;
                if (text is null || (field.Required && string.IsNullOrWhiteSpace(text)))
                {
                    throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是文本。");
                }

                break;
            case PluginFieldTypes.Enum:
                var enumValue = value is JsonValue enumJson && enumJson.TryGetValue<string>(out var candidate)
                    ? candidate
                    : null;
                if (enumValue is null || field.EnumValues?.Contains(enumValue, StringComparer.Ordinal) != true)
                {
                    throw Invalid($"插件 {pluginName} 的字段 {field.Name} 取值不合法。");
                }

                break;
            case PluginFieldTypes.StringList:
                ValidateStringList(pluginName, field, value);
                break;
            case PluginFieldTypes.IntList:
                ValidateIntList(pluginName, field, value);
                break;
            case PluginFieldTypes.Headers:
                ValidateHeaders(pluginName, field, value);
                break;
            default:
                throw Invalid($"插件 {pluginName} 的字段 {field.Name} 类型未知。");
        }
    }

    private static void ValidateNumber(string pluginName, PluginField field, JsonNode value)
    {
        if (!TryGetDouble(value, out var number))
        {
            throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是数字。");
        }

        if ((field.Min is { } min && number < min) || (field.Max is { } max && number > max))
        {
            throw Invalid($"插件 {pluginName} 的字段 {field.Name} 超出允许范围。");
        }
    }

    private static void ValidateInteger(string pluginName, PluginField field, JsonNode value)
    {
        if (!TryGetDouble(value, out var number) || number != Math.Floor(number))
        {
            throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是整数。");
        }

        if ((field.Min is { } min && number < min) || (field.Max is { } max && number > max))
        {
            throw Invalid($"插件 {pluginName} 的字段 {field.Name} 超出允许范围。");
        }
    }

    private static void ValidateStringList(string pluginName, PluginField field, JsonNode value)
    {
        if (value is not JsonArray array
            || array.Any(x => x is not JsonValue item || !item.TryGetValue<string>(out _)))
        {
            throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是字符串列表。");
        }
    }

    private static void ValidateIntList(string pluginName, PluginField field, JsonNode value)
    {
        if (value is not JsonArray array
            || array.Any(x => x is not JsonValue item || !TryGetDouble(item, out var number)
                              || number != Math.Floor(number)))
        {
            throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是整数列表。");
        }
    }

    private static void ValidateHeaders(string pluginName, PluginField field, JsonNode value)
    {
        if (value is not JsonObject headers)
        {
            throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是请求头映射。");
        }

        foreach (var header in headers)
        {
            if (!IsValidHeaderName(header.Key))
            {
                throw Invalid($"插件 {pluginName} 的请求头名称 {header.Key} 不合法。");
            }

            if (header.Value is not JsonValue headerValue || !headerValue.TryGetValue<string>(out _))
            {
                throw Invalid($"插件 {pluginName} 的请求头 {header.Key} 值必须是文本。");
            }

            if (field.Name is "headers.set" or "headers.add"
                && ReservedHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase))
            {
                throw Invalid($"请求头 {header.Key} 由系统管理，不能在插件中覆盖。");
            }
        }
    }

    private static bool IsValidHeaderName(string name)
        => name.Length is > 0 and <= 128
           && name.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.');

    private static bool TryGetDouble(JsonNode value, out double number)
    {
        number = 0;

        if (value is not JsonValue jsonValue)
        {
            return false;
        }

        if (jsonValue.TryGetValue<double>(out number))
        {
            return true;
        }

        if (jsonValue.TryGetValue<long>(out var integer))
        {
            number = integer;
            return true;
        }

        return false;
    }

    private static bool IsEmpty(JsonNode? value)
        => value is null
           || (value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text) && string.IsNullOrWhiteSpace(text));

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

    private static BusinessErrorException Invalid(string message)
        => BusinessErrorException.Invalid("invalid_plugin", message);
}
