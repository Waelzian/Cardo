using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Declarative;

public sealed partial class DeclarativeImportService
{
    private static JsonObject ParseDocument(string text)
    {
        try
        {
            return DeclarativeCodec.Parse(text) as JsonObject
                   ?? throw new JsonException("root");
        }
        catch (Exception ex) when (ex is JsonException or YamlDotNet.Core.YamlException or InvalidCastException)
        {
            throw BusinessErrorException.Invalid("declarative_invalid", "文档不是合法的 JSON/YAML。");
        }
    }

    private static string? ReadId(string section, JsonObject body)
    {
        var field = section == "consumers" ? "username" : "id";
        return TryReadString(body[field], out var value) && value.Length > 0 ? value : null;
    }

    /// <summary>类型安全的字符串读取：非字符串值按缺失处理，不抛异常。</summary>
    private static bool TryReadString(JsonNode? node, out string value)
    {
        if (node is JsonValue jsonValue
            && jsonValue.TryGetValue<string>(out var text)
            && text is not null)
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static bool TryReadInt(JsonNode? node, out int value)
    {
        value = 0;

        return node is JsonValue jsonValue && jsonValue.TryGetValue(out value);
    }

    private static bool TryReadBool(JsonNode? node, out bool value)
    {
        value = false;

        return node is JsonValue jsonValue && jsonValue.TryGetValue(out value);
    }

    private static IEnumerable<KeyValuePair<string, JsonObject>> ReadCredentials(
        string section,
        string username,
        JsonObject body)
    {
        if (section != "consumers" || body["credentials"] is not JsonArray credentials)
        {
            yield break;
        }

        foreach (var node in credentials.OfType<JsonObject>())
        {
            if (TryReadString(node["id"], out var id) && id.Length > 0)
            {
                yield return new KeyValuePair<string, JsonObject>($"{username}/{id}", node);
            }
        }
    }

    private static JsonObject ParseBody(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    /// <summary>比较用哈希：去掉 Cardo 标签与 APISIX 时间字段，并把两种密钥标记归一。</summary>
    private static string ComparableHash(JsonObject body)
    {
        var clone = (JsonObject)body.DeepClone();
        Strip(clone);
        return ResourceNormalizer.Hash(clone);
    }

    private static void Strip(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                obj.Remove("labels");
                obj.Remove("_meta");
                obj.Remove("create_time");
                obj.Remove("update_time");

                foreach (var pair in obj.ToList())
                {
                    if (pair.Value is JsonValue value
                        && value.TryGetValue<string>(out var text)
                        && text is "__cardo_secret__" or DeclarativeFormat.SecretMarker)
                    {
                        obj[pair.Key] = "__secret__";
                        continue;
                    }

                    Strip(pair.Value);
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue value
                        && value.TryGetValue<string>(out var text)
                        && text is "__cardo_secret__" or DeclarativeFormat.SecretMarker)
                    {
                        array[i] = "__secret__";
                        continue;
                    }

                    Strip(array[i]);
                }

                break;
        }
    }

    private static void MarkAdoptInvalid(List<DeclarativeItemResult> items, string reason)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Action == "adopt")
            {
                items[i] = items[i] with { Action = "invalid", Reason = reason };
            }
        }
    }

    private static void SetItem(
        List<DeclarativeItemResult> items,
        string section,
        string id,
        string action,
        string reason)
    {
        var index = items.FindIndex(x => x.Kind == section && x.Id == id);

        if (index >= 0)
        {
            items[index] = new DeclarativeItemResult(section, id, action, reason);
        }
        else
        {
            items.Add(new DeclarativeItemResult(section, id, action, reason));
        }
    }

    private sealed record AdoptPlan(
        string Section,
        string NativeKind,
        string ResourceId,
        JsonObject Body,
        List<string> SecretFields,
        GatewayNativeResource? Existing,
        string Action);

    private sealed record ReferenceSets(
        HashSet<string> Upstreams,
        HashSet<string> Services,
        HashSet<string> PluginConfigs,
        HashSet<string> ConsumerGroups);
}
