using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

public static partial class JsonSchemaLite
{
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
}
