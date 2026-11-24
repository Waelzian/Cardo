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
    IReadOnlyDictionary<string, JsonObject> Schemas);

/// <summary>
/// 插件配置的保存期校验：位置、拒绝清单、类型化字段、schema 驱动插件的基础类型/必填，
/// 以及 api_key 路由的 consumer 依赖。编译与发布预检再做 APISIX schema 兜底。
/// </summary>
public static class PluginValidator
{
    private static readonly string[] ReservedHeaders = ["authorization", "x-cardo-route-id"];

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

            PluginSupport.EnsurePosition(name, context.Position);

            if (PluginSupport.IsSystemGenerated(name) && name != "proxy-rewrite")
            {
                throw Invalid($"插件 {name} 由保护类型或系统生成，不能手工配置。");
            }

            if (pair.Value is not JsonObject instance)
            {
                throw Invalid($"插件 {name} 的配置必须是 JSON 对象。");
            }

            if (instance["_meta"] is not null)
            {
                throw Invalid($"插件 {name} 的 _meta 不开放配置。");
            }

            var typed = PluginCatalog.Find(name);
            JsonObject value;

            if (typed is not null)
            {
                var leaves = Flatten(name, instance, typed);
                ValidateFields(name, typed, leaves, context, instance);
                ValidateConsumerKey(name, leaves, context);
                value = Expand(name, instance, typed);
            }
            else
            {
                value = (JsonObject)instance.DeepClone();

                if (context.Schemas.TryGetValue(name, out var schema))
                {
                    JsonSchemaLite.Validate(name, value, schema);
                }
            }

            if (PluginSupport.RequiresConsumer(name) && context.ApiKeyProtection
                && name == "consumer-restriction")
            {
                throw Invalid("消费者绑定由路由的 api_key 保护类型生成，不能手工配置 consumer-restriction。");
            }

            if (PluginSupport.RequiresApiKeyAuth(name) && !context.ApiKeyProtection)
            {
                throw Invalid($"插件 {name} 依赖消费者身份，只能用于 api_key 路由。");
            }

            var requiredScheme = PluginSupport.RequiredUpstreamScheme(name);
            if (requiredScheme is not null
                && !string.Equals(context.UpstreamScheme, requiredScheme, StringComparison.Ordinal)
                && !(requiredScheme == "ws"
                     && context.UpstreamScheme is "ws" or "wss"))
            {
                throw Invalid($"插件 {name} 要求上游 scheme 为 {requiredScheme}。");
            }

            normalized[name] = value;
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
            expanded[pair.Key] = definition is null
                ? instance.DeepClone()
                : Expand(pair.Key, instance, definition);
        }

        return expanded;
    }

    public static IReadOnlyList<string> Names(JsonObject plugins)
        => plugins.Select(x => x.Key).ToList();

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
                throw Invalid($"插件 {pluginName} 的字段 {field.Name} 不能为空。");
            }
        }

        if (unknown.Count == 0)
        {
            return;
        }

        if (!context.Schemas.TryGetValue(pluginName, out var schema))
        {
            throw Invalid(
                $"插件 {pluginName} 的字段 {string.Join("、", unknown)} 不在面板目录内；请先探测插件目录后再保存。");
        }

        JsonSchemaLite.Validate(pluginName, instance, schema);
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

        if (!context.ApiKeyProtection)
        {
            throw Invalid($"插件 {pluginName} 的 key=consumer_name 只能用于 api_key 路由。");
        }

        if (TryGetString(leaves, "key_type", out var keyType) && keyType != "var")
        {
            throw Invalid($"插件 {pluginName} 使用 consumer_name 时 key_type 必须是 var。");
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
                throw Invalid($"插件 {pluginName} 的字段 {field.Name} 不能为空。");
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
                    throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是布尔值。");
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
                    throw Invalid($"插件 {pluginName} 的字段 {field.Name} 取值不合法。");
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
                    throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是 JSON 对象或数组。");
                }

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

    private static void ValidateText(string pluginName, PluginField field, JsonNode value)
    {
        var text = value is JsonValue textValue && textValue.TryGetValue<string>(out var candidateText)
            ? candidateText
            : null;

        if (text is null || (field.Required && string.IsNullOrWhiteSpace(text)))
        {
            throw Invalid($"插件 {pluginName} 的字段 {field.Name} 必须是文本。");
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

    private static void ValidateStringListOrWildcard(
        string pluginName,
        PluginField field,
        JsonNode value)
    {
        if (value is JsonValue single
            && single.TryGetValue<string>(out var text)
            && text == "*")
        {
            return;
        }

        ValidateStringList(pluginName, field, value);
    }

    private static void ValidateNumberOrVariable(
        string pluginName,
        PluginField field,
        JsonNode value)
    {
        if (value is JsonValue json && json.TryGetValue<string>(out var text))
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw Invalid($"插件 {pluginName} 的字段 {field.Name} 不能为空。");
            }

            return;
        }

        ValidateNumber(pluginName, field, value);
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

            if (header.Value is not JsonValue headerValue
                || (!headerValue.TryGetValue<string>(out _) && !TryGetDouble(headerValue, out _)))
            {
                throw Invalid($"插件 {pluginName} 的请求头 {header.Key} 值必须是文本或数字。");
            }

            if (pluginName == "proxy-rewrite"
                && field.Name is "headers.set" or "headers.add"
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

    private static BusinessErrorException Invalid(string message)
        => BusinessErrorException.Invalid("invalid_plugin", message);
}

/// <summary>
/// APISIX 插件 schema 的最小校验子集：类型、必填、枚举、属性与数组。if/then/else 由发布预检兜底。
/// </summary>
public static class JsonSchemaLite
{
    public static void Validate(string pluginName, JsonNode instance, JsonObject schema)
        => ValidateNode(pluginName, instance, schema, "配置");

    private static void ValidateNode(string pluginName, JsonNode? instance, JsonObject schema, string path)
    {
        if (instance is null)
        {
            return;
        }

        if (schema["anyOf"] is JsonArray anyOf)
        {
            if (!anyOf.OfType<JsonObject>().Any(candidate => Matches(pluginName, instance, candidate, path)))
            {
                throw Invalid($"插件 {pluginName} 的 {path} 不符合任何允许的形式。");
            }

            return;
        }

        if (schema["oneOf"] is JsonArray oneOf)
        {
            if (!oneOf.OfType<JsonObject>().Any(candidate => Matches(pluginName, instance, candidate, path)))
            {
                throw Invalid($"插件 {pluginName} 的 {path} 不符合任何允许的形式。");
            }

            return;
        }

        var typeNode = schema["type"];
        var type = typeNode is JsonValue typeValue && typeValue.TryGetValue<string>(out var typeText)
            ? typeText
            : null;

        // APISIX schema 的 oneOf 分支常用纯 required/properties 描述对象。
        if (type is null
            && (schema["required"] is JsonArray || schema["properties"] is JsonObject))
        {
            type = "object";
        }

        switch (type)
        {
            case "object":
                ValidateObject(pluginName, instance, schema, path);
                break;
            case "array":
                ValidateArray(pluginName, instance, schema, path);
                break;
            case "string":
                ValidateString(pluginName, instance, schema, path);
                break;
            case "integer":
                ValidateInteger(pluginName, instance, schema, path);
                break;
            case "number":
                ValidateNumber(pluginName, instance, schema, path);
                break;
            case "boolean":
                if (instance is not JsonValue boolean || !boolean.TryGetValue<bool>(out _))
                {
                    throw Invalid($"插件 {pluginName} 的 {path} 必须是布尔值。");
                }

                break;
        }
    }

    private static void ValidateObject(
        string pluginName,
        JsonNode instance,
        JsonObject schema,
        string path)
    {
        if (instance is not JsonObject obj)
        {
            throw Invalid($"插件 {pluginName} 的 {path} 必须是对象。");
        }

        if (schema["required"] is JsonArray required)
        {
            foreach (var name in required.Select(x => x?.GetValue<string>()).Where(x => x is not null))
            {
                if (!obj.ContainsKey(name!))
                {
                    throw Invalid($"插件 {pluginName} 的 {path}.{name} 不能为空。");
                }
            }
        }

        var properties = schema["properties"] as JsonObject;

        foreach (var pair in obj)
        {
            if (pair.Key == "_meta")
            {
                throw Invalid($"插件 {pluginName} 的 _meta 不开放配置。");
            }

            if (properties?[pair.Key] is JsonObject childSchema)
            {
                ValidateNode(pluginName, pair.Value, childSchema, $"{path}.{pair.Key}");
                continue;
            }

            if (properties is not null
                && schema["patternProperties"] is not JsonObject
                && schema["additionalProperties"] is JsonValue additional
                && additional.TryGetValue<bool>(out var allowAdditional)
                && !allowAdditional)
            {
                throw Invalid($"插件 {pluginName} 不支持字段 {path}.{pair.Key}。");
            }
        }
    }

    private static void ValidateArray(
        string pluginName,
        JsonNode instance,
        JsonObject schema,
        string path)
    {
        if (instance is not JsonArray array)
        {
            throw Invalid($"插件 {pluginName} 的 {path} 必须是数组。");
        }

        if (schema["minItems"] is JsonValue min && array.Count < min.GetValue<int>())
        {
            throw Invalid($"插件 {pluginName} 的 {path} 至少需要 {min.GetValue<int>()} 项。");
        }

        if (schema["items"] is JsonObject itemSchema)
        {
            for (var i = 0; i < array.Count; i++)
            {
                ValidateNode(pluginName, array[i], itemSchema, $"{path}[{i}]");
            }
        }
    }

    private static void ValidateString(
        string pluginName,
        JsonNode instance,
        JsonObject schema,
        string path)
    {
        if (instance is not JsonValue value || !value.TryGetValue<string>(out var text))
        {
            throw Invalid($"插件 {pluginName} 的 {path} 必须是文本。");
        }

        if (schema["enum"] is JsonArray enumValues
            && !enumValues.Any(x => string.Equals(x?.GetValue<string>(), text, StringComparison.Ordinal)))
        {
            throw Invalid($"插件 {pluginName} 的 {path} 取值不合法。");
        }

        if (schema["minLength"] is JsonValue min && text.Length < min.GetValue<int>())
        {
            throw Invalid($"插件 {pluginName} 的 {path} 长度不足。");
        }

        if (schema["maxLength"] is JsonValue max && text.Length > max.GetValue<int>())
        {
            throw Invalid($"插件 {pluginName} 的 {path} 长度超限。");
        }
    }

    private static void ValidateInteger(
        string pluginName,
        JsonNode instance,
        JsonObject schema,
        string path)
    {
        if (!TryGetDouble(instance, out var number) || number != Math.Floor(number))
        {
            throw Invalid($"插件 {pluginName} 的 {path} 必须是整数。");
        }

        ValidateRange(pluginName, schema, path, number);
    }

    private static void ValidateNumber(
        string pluginName,
        JsonNode instance,
        JsonObject schema,
        string path)
    {
        if (!TryGetDouble(instance, out var number))
        {
            throw Invalid($"插件 {pluginName} 的 {path} 必须是数字。");
        }

        ValidateRange(pluginName, schema, path, number);
    }

    private static void ValidateRange(string pluginName, JsonObject schema, string path, double number)
    {
        if (schema["minimum"] is JsonValue minimum && number < minimum.GetValue<double>())
        {
            throw Invalid($"插件 {pluginName} 的 {path} 小于最小值。");
        }

        if (schema["maximum"] is JsonValue maximum && number > maximum.GetValue<double>())
        {
            throw Invalid($"插件 {pluginName} 的 {path} 大于最大值。");
        }
    }

    private static bool Matches(string pluginName, JsonNode instance, JsonObject schema, string path)
    {
        try
        {
            ValidateNode(pluginName, instance, schema, path);
            return true;
        }
        catch (BusinessErrorException)
        {
            return false;
        }
    }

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

    private static BusinessErrorException Invalid(string message)
        => BusinessErrorException.Invalid("invalid_plugin", message);
}
