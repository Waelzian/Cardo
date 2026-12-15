using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// APISIX 插件 schema 的最小校验子集：类型、必填、枚举、属性与数组。if/then/else 由发布预检兜底。
/// </summary>
public static partial class JsonSchemaLite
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
}
