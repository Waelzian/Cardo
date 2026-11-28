using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Compilation;
using YamlDotNet.Serialization;

namespace Cardo.GatewayControl.Declarative;

/// <summary>声明式文档的 JSON/YAML 编解码与校验和。只支持 JSON 兼容子集。</summary>
public static class DeclarativeCodec
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string ToJson(JsonObject document)
        => document.ToJsonString(JsonOptions);

    public static string ToYaml(JsonObject document)
    {
        var plain = ToPlain(document);
        return new SerializerBuilder()
            .WithIndentedSequences()
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
            .Build()
            .Serialize(plain);
    }

    /// <summary>按内容判断：首个非空字符为 { 时按 JSON，否则按 YAML。</summary>
    public static JsonNode Parse(string text)
    {
        var trimmed = text.TrimStart();

        if (trimmed.StartsWith('{'))
        {
            return JsonNode.Parse(text) ?? throw new JsonException("文档为空。");
        }

        var plain = new DeserializerBuilder()
            .WithAttemptingUnquotedStringTypeDeserialization()
            .Build()
            .Deserialize<object>(text);

        return ToJsonNode(plain);
    }

    public static string ComputeChecksum(JsonObject document)
    {
        var clone = (JsonObject)document.DeepClone();
        clone.Remove("checksum");

        if (clone["_cardo"] is JsonObject metadata)
        {
            metadata.Remove("checksum");
        }

        return "sha256:" + ResourceNormalizer.HashText(ResourceNormalizer.Serialize(clone));
    }

    private static object? ToPlain(JsonNode? node) => node switch
    {
        null => null,
        JsonObject obj => obj.ToDictionary(pair => pair.Key, pair => ToPlain(pair.Value)),
        JsonArray array => array.Select(ToPlain).ToList(),
        JsonValue value => value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.Number => value.TryGetValue<long>(out var l) ? l : value.GetValue<double>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        },
        _ => node.ToJsonString(),
    };

    private static JsonNode ToJsonNode(object? value) => value switch
    {
        null => JsonValue.Create((string?)null)!,
        Dictionary<object, object> map => MapObject(map),
        IDictionary<string, object> map => MapStringObject(map),
        List<object> list => new JsonArray(list.Select(ToJsonNode).ToArray()),
        IEnumerable<object> list => new JsonArray(list.Select(ToJsonNode).ToArray()),
        bool b => JsonValue.Create(b)!,
        int i => JsonValue.Create(i)!,
        long l => JsonValue.Create(l)!,
        double d => JsonValue.Create(d)!,
        decimal m => JsonValue.Create(m)!,
        string s => JsonValue.Create(s)!,
        _ => JsonValue.Create(value.ToString())!,
    };

    private static JsonObject MapObject(Dictionary<object, object> map)
    {
        var result = new JsonObject();

        foreach (var pair in map)
        {
            result[pair.Key.ToString()!] = ToJsonNode(pair.Value);
        }

        return result;
    }

    private static JsonObject MapStringObject(IDictionary<string, object> map)
    {
        var result = new JsonObject();

        foreach (var pair in map)
        {
            result[pair.Key] = ToJsonNode(pair.Value);
        }

        return result;
    }
}
