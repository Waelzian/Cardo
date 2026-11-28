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
    PluginPolicySnapshot? Policy = null);

/// <summary>
/// 插件配置的保存期校验：位置、拒绝清单、类型化字段、schema 驱动插件的基础类型/必填，
/// 以及 api_key 路由的 consumer 依赖。编译与发布预检再做 APISIX schema 兜底。
/// </summary>
public static class PluginValidator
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

            PluginSupport.EnsurePosition(name, context.Position, context.Policy);

            if (PluginSupport.IsSystemGenerated(name) && name != "proxy-rewrite")
            {
                throw InvalidPlugin(name, $"插件 {name} 由保护类型或系统生成，不能手工配置。");
            }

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

            if (PluginSupport.RequiresApiKeyAuth(name) && !context.ApiKeyProtection)
            {
                throw InvalidPlugin(name, $"插件 {name} 依赖消费者身份，只能用于 api_key 路由。");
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

        if (!context.ApiKeyProtection)
        {
            throw InvalidField(pluginName, "key", $"插件 {pluginName} 的 key=consumer_name 只能用于 api_key 路由。");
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

    private static void ValidateNumber(string pluginName, PluginField field, JsonNode value)
    {
        if (!TryGetDouble(value, out var number))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是数字。");
        }

        if ((field.Min is { } min && number < min) || (field.Max is { } max && number > max))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 超出允许范围。");
        }
    }

    private static void ValidateInteger(string pluginName, PluginField field, JsonNode value)
    {
        if (!TryGetDouble(value, out var number) || number != Math.Floor(number))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是整数。");
        }

        if ((field.Min is { } min && number < min) || (field.Max is { } max && number > max))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 超出允许范围。");
        }
    }

    private static void ValidateText(string pluginName, PluginField field, JsonNode value)
    {
        var text = value is JsonValue textValue && textValue.TryGetValue<string>(out var candidateText)
            ? candidateText
            : null;

        if (text is null || (field.Required && string.IsNullOrWhiteSpace(text)))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是文本。");
        }

        if (text.Length > MaxTextLength)
        {
            throw InvalidField(
                pluginName,
                field.Name,
                $"插件 {pluginName} 的字段 {field.Name} 不能超过 {MaxTextLength} 个字符。");
        }
    }

    private static void ValidateStringList(string pluginName, PluginField field, JsonNode value)
    {
        if (value is not JsonArray array
            || array.Any(x => x is not JsonValue item || !item.TryGetValue<string>(out _)))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是字符串列表。");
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
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 不能为空。");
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
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是整数列表。");
        }
    }

    private static void ValidateHeaders(string pluginName, PluginField field, JsonNode value)
    {
        if (value is not JsonObject headers)
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是请求头映射。");
        }

        foreach (var header in headers)
        {
            if (!IsValidHeaderName(header.Key))
            {
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的请求头名称 {header.Key} 不合法。");
            }

            if (header.Value is not JsonValue headerValue
                || (!headerValue.TryGetValue<string>(out _) && !TryGetDouble(headerValue, out _)))
            {
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的请求头 {header.Key} 值必须是文本或数字。");
            }

            if (pluginName == "proxy-rewrite"
                && field.Name is "headers.set" or "headers.add"
                && ReservedHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase))
            {
                throw InvalidField(pluginName, field.Name, $"请求头 {header.Key} 由系统管理，不能在插件中覆盖。");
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
        => ValidateNode(pluginName, instance, ResolveRefs(schema), "");

    /// <summary>展开本地 $ref（#/definitions、#/$defs）；循环引用保留原样由类型校验兜底。</summary>
    private static JsonObject ResolveRefs(JsonObject root)
        => ResolveNode(root, root, new HashSet<string>(StringComparer.Ordinal)) as JsonObject ?? root;

    private static JsonNode? ResolveNode(JsonNode? node, JsonObject root, HashSet<string> seen)
    {
        if (node is JsonObject obj)
        {
            if (obj["$ref"] is JsonValue refValue
                && refValue.TryGetValue<string>(out var reference)
                && reference.StartsWith("#/", StringComparison.Ordinal))
            {
                if (!seen.Add(reference))
                {
                    return obj.DeepClone();
                }

                var target = ResolvePointer(root, reference);

                if (target is not JsonObject targetObject)
                {
                    return obj.DeepClone();
                }

                var merged = (JsonObject)targetObject.DeepClone();

                foreach (var pair in obj.Where(x => x.Key != "$ref"))
                {
                    merged[pair.Key] = ResolveNode(pair.Value?.DeepClone(), root, seen);
                }

                return ResolveNode(merged, root, seen);
            }

            var result = new JsonObject();

            foreach (var pair in obj)
            {
                result[pair.Key] = ResolveNode(pair.Value?.DeepClone(), root, seen);
            }

            return result;
        }

        if (node is JsonArray array)
        {
            var result = new JsonArray();

            foreach (var item in array)
            {
                result.Add(ResolveNode(item?.DeepClone(), root, seen));
            }

            return result;
        }

        return node?.DeepClone();
    }

    private static JsonNode? ResolvePointer(JsonObject root, string reference)
    {
        JsonNode? current = root;

        foreach (var segment in reference[2..].Split('/'))
        {
            var name = segment.Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);
            current = current switch
            {
                JsonObject obj => obj[name],
                JsonArray array when int.TryParse(name, out var index) && index < array.Count =>
                    array[index],
                _ => null,
            };

            if (current is null)
            {
                return null;
            }
        }

        return current;
    }

    private static void ValidateNode(string pluginName, JsonNode? instance, JsonObject schema, string path)
    {
        if (instance is null)
        {
            return;
        }

        if (schema["const"] is JsonValue constant && !JsonNode.DeepEquals(instance, constant))
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 取值不合法。");
        }

        // APISIX 的 if 条件常用 {enum:[...]} 而不写 type；这里必须先按枚举判断，
        // 否则 IfMatches 会把任何 policy 都当成命中，进而误触发 then 的必填。
        if (schema["enum"] is JsonArray enumNode && instance is JsonValue)
        {
            if (!enumNode.Any(candidate => JsonNode.DeepEquals(candidate, instance)))
            {
                throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 取值不合法。");
            }
        }

        if (schema["if"] is JsonObject condition)
        {
            if (IfMatches(instance, condition))
            {
                if (schema["then"] is JsonObject then)
                {
                    ValidateNode(pluginName, instance, then, path);
                }
            }
            else if (schema["else"] is JsonObject otherwise)
            {
                ValidateNode(pluginName, instance, otherwise, path);
            }
        }

        if (schema["allOf"] is JsonArray allOf)
        {
            foreach (var candidate in allOf.OfType<JsonObject>())
            {
                ValidateNode(pluginName, instance, candidate, path);
            }
        }

        if (schema["not"] is JsonObject notSchema && Matches(pluginName, instance, notSchema, path))
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 命中禁止的形式。");
        }

        if (schema["anyOf"] is JsonArray anyOf)
        {
            if (!anyOf.OfType<JsonObject>().Any(candidate => Matches(pluginName, instance, candidate, path)))
            {
                throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 不符合任何允许的形式。");
            }

            return;
        }

        if (schema["oneOf"] is JsonArray oneOf)
        {
            var matches = oneOf.OfType<JsonObject>()
                .Count(candidate => Matches(pluginName, instance, candidate, path));

            if (matches != 1)
            {
                throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须恰好符合一种形式。");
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
                    throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是布尔值。");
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
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是对象。");
        }

        if (schema["minProperties"] is JsonValue minProperties
            && obj.Count < minProperties.GetValue<int>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 至少需要 {minProperties.GetValue<int>()} 个字段。");
        }

        if (schema["maxProperties"] is JsonValue maxProperties
            && obj.Count > maxProperties.GetValue<int>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 最多允许 {maxProperties.GetValue<int>()} 个字段。");
        }

        if (schema["required"] is JsonArray required)
        {
            foreach (var name in required.Select(x => x?.GetValue<string>()).OfType<string>())
            {
                if (!obj.TryGetPropertyValue(name, out var value) || IsEmpty(value))
                {
                    throw InvalidField(pluginName, JoinPath(path, name), $"插件 {pluginName} 的 {Display(JoinPath(path, name))} 不能为空。");
                }
            }
        }

        var properties = schema["properties"] as JsonObject;

        foreach (var pair in obj)
        {
            if (pair.Key == "_meta")
            {
                throw InvalidField(pluginName, JoinPath(path, "_meta"), $"插件 {pluginName} 的 {Display(path)}._meta 不开放配置。");
            }

            if (properties?[pair.Key] is JsonObject childSchema)
            {
                ValidateNode(pluginName, pair.Value, childSchema, JoinPath(path, pair.Key));
                continue;
            }

            if (properties is not null
                && schema["patternProperties"] is not JsonObject
                && schema["additionalProperties"] is JsonObject additionalSchema)
            {
                ValidateNode(pluginName, pair.Value, additionalSchema, JoinPath(path, pair.Key));
                continue;
            }

            if (properties is not null
                && schema["patternProperties"] is not JsonObject
                && schema["additionalProperties"] is JsonValue additional
                && additional.TryGetValue<bool>(out var allowAdditional)
                && !allowAdditional)
            {
                throw InvalidField(pluginName, JoinPath(path, pair.Key), $"插件 {pluginName} 的 {Display(path)} 不支持字段 {pair.Key}。");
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
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是数组。");
        }

        if (schema["minItems"] is JsonValue min && array.Count < min.GetValue<int>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 至少需要 {min.GetValue<int>()} 项。");
        }

        if (schema["maxItems"] is JsonValue maxItems && array.Count > maxItems.GetValue<int>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 最多允许 {maxItems.GetValue<int>()} 项。");
        }

        if (schema["uniqueItems"] is JsonValue unique
            && unique.TryGetValue<bool>(out var requireUnique)
            && requireUnique)
        {
            for (var i = 0; i < array.Count; i++)
            {
                for (var j = i + 1; j < array.Count; j++)
                {
                    if (JsonNode.DeepEquals(array[i], array[j]))
                    {
                        throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 不能包含重复项。");
                    }
                }
            }
        }

        if (schema["items"] is JsonObject itemSchema)
        {
            for (var i = 0; i < array.Count; i++)
            {
                ValidateNode(pluginName, array[i], itemSchema, path.Length == 0 ? $"[{i}]" : $"{path}[{i}]");
            }
        }
        else if (schema["items"] is JsonArray itemSchemas)
        {
            for (var i = 0; i < array.Count && i < itemSchemas.Count; i++)
            {
                if (itemSchemas[i] is JsonObject item)
                {
                    ValidateNode(pluginName, array[i], item, path.Length == 0 ? $"[{i}]" : $"{path}[{i}]");
                }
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
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是文本。");
        }

        if (schema["enum"] is JsonArray enumValues
            && !enumValues.Any(x => string.Equals(x?.GetValue<string>(), text, StringComparison.Ordinal)))
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 取值不合法。");
        }

        if (schema["minLength"] is JsonValue min && text.Length < min.GetValue<int>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 长度不足。");
        }

        if (schema["maxLength"] is JsonValue max && text.Length > max.GetValue<int>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 长度超限。");
        }

        if (schema["pattern"] is JsonValue patternValue
            && patternValue.TryGetValue<string>(out var pattern)
            && pattern.Length > 0)
        {
            try
            {
                if (!System.Text.RegularExpressions.Regex.IsMatch(
                        text,
                        pattern,
                        System.Text.RegularExpressions.RegexOptions.CultureInvariant,
                        TimeSpan.FromMilliseconds(100)))
                {
                    throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 格式不匹配。");
                }
            }
            catch (ArgumentException)
            {
                throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 的 schema 正则不合法。");
            }
            catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
            {
                throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 校验超时。");
            }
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
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是整数。");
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
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是数字。");
        }

        ValidateRange(pluginName, schema, path, number);
    }

    private static void ValidateRange(string pluginName, JsonObject schema, string path, double number)
    {
        if (schema["minimum"] is JsonValue minimum && number < minimum.GetValue<double>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 小于最小值。");
        }

        if (schema["maximum"] is JsonValue maximum && number > maximum.GetValue<double>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 大于最大值。");
        }

        ValidateExclusive(pluginName, schema, path, number, "exclusiveMinimum", isMinimum: true);
        ValidateExclusive(pluginName, schema, path, number, "exclusiveMaximum", isMinimum: false);

        if (schema["multipleOf"] is JsonValue multiple && multiple.TryGetValue<double>(out var factor) && factor > 0)
        {
            var quotient = number / factor;

            if (Math.Abs(quotient - Math.Round(quotient)) > 1e-9)
            {
                throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是 {factor} 的倍数。");
            }
        }
    }

    private static void ValidateExclusive(
        string pluginName,
        JsonObject schema,
        string path,
        double number,
        string keyword,
        bool isMinimum)
    {
        if (schema[keyword] is not JsonValue value)
        {
            return;
        }

        double threshold;

        if (value.TryGetValue<bool>(out var enabled))
        {
            if (!enabled)
            {
                return;
            }

            var baseKeyword = isMinimum ? "minimum" : "maximum";

            if (schema[baseKeyword] is not JsonValue baseValue
                || !TryGetDouble(baseValue, out threshold))
            {
                return;
            }
        }
        else if (!TryGetDouble(value, out threshold))
        {
            return;
        }

        if (isMinimum ? number <= threshold : number >= threshold)
        {
            throw InvalidField(
                pluginName,
                path,
                $"插件 {pluginName} 的 {Display(path)} 必须{(isMinimum ? "大于" : "小于")} {threshold}。");
        }
    }

    private static bool IfMatches(JsonNode instance, JsonObject schema)
    {
        if (instance is not JsonObject obj)
        {
            return false;
        }

        if (schema["required"] is JsonArray required
            && required.Any(x => x?.GetValue<string>() is { } name && !obj.ContainsKey(name)))
        {
            return false;
        }

        if (schema["properties"] is JsonObject properties)
        {
            foreach (var pair in properties)
            {
                if (obj[pair.Key] is not { } node || pair.Value is not JsonObject propertySchema)
                {
                    return false;
                }

                try
                {
                    ValidateNode("", node, propertySchema, pair.Key);
                }
                catch (BusinessErrorException)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsEmpty(JsonNode? value)
        => value is null
           || (value is JsonValue jsonValue
               && jsonValue.TryGetValue<string>(out var text)
               && string.IsNullOrWhiteSpace(text));

    private static string JoinPath(string path, string name)
        => path.Length == 0 ? name : $"{path}.{name}";

    private static string Display(string path)
        => path.Length == 0 ? "配置" : path;

    private static BusinessErrorException InvalidField(string pluginName, string path, string message)
        => BusinessErrorException.InvalidField(
            "invalid_plugin",
            string.IsNullOrEmpty(pluginName) ? path : $"{pluginName}.{path}",
            message);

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
