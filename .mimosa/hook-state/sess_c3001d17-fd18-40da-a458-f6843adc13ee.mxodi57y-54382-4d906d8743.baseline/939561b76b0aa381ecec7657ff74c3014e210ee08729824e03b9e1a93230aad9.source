using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using YamlDotNet.Serialization;

namespace Cardo.Apps.Infrastructure;

/// <summary>manifest 解析与规范化 JSON。签名和哈希都基于规范化 JSON（对象键排序）。</summary>
public static class AppPackageManifestParser
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new FlexibleBoolConverter(),
            new FlexibleInt32Converter(),
            new FlexibleInt64Converter(),
            new FlexibleDoubleConverter(),
            new FlexibleStringConverter(),
        },
    };

    private static readonly JsonSerializerOptions IndentedOptions = new(JsonOptions)
    {
        WriteIndented = true,
    };

    /// <summary>接受 JSON 或 YAML 文本，返回强类型 manifest。</summary>
    public static AppPackageManifest Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("manifest 不能为空。");
        }

        var trimmed = text.TrimStart();
        string json;
        if (trimmed.StartsWith('{'))
        {
            json = text;
        }
        else
        {
            var yaml = new DeserializerBuilder().Build().Deserialize<object>(text);
            json = JsonSerializer.Serialize(yaml, JsonOptions);
        }

        try
        {
            return JsonSerializer.Deserialize<AppPackageManifest>(json, JsonOptions)
                   ?? throw new InvalidOperationException("manifest 解析结果为空。");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"manifest 不是合法的应用包定义：{ex.Message}", ex);
        }
    }

    /// <summary>规范化 JSON：对象键按 Ordinal 排序，去掉 null 与空白差异。</summary>
    public static string Canonicalize(AppPackageManifest manifest)
        => Canonicalize(JsonSerializer.SerializeToNode(manifest, JsonOptions)!);

    public static string Canonicalize(JsonNode node)
    {
        var builder = new StringBuilder();
        Write(node, builder);
        return builder.ToString();
    }

    public static string ToIndentedJson(AppPackageManifest manifest)
        => JsonSerializer.Serialize(manifest, IndentedOptions);

    private static void Write(JsonNode? node, StringBuilder builder)
    {
        switch (node)
        {
            case null:
                builder.Append("null");
                break;
            case JsonObject obj:
                builder.Append('{');
                var first = true;
                foreach (var pair in obj.OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    if (pair.Value is null)
                    {
                        continue;
                    }

                    if (!first)
                    {
                        builder.Append(',');
                    }

                    first = false;
                    builder.Append(JsonSerializer.Serialize(pair.Key));
                    builder.Append(':');
                    Write(pair.Value, builder);
                }

                builder.Append('}');
                break;
            case JsonArray array:
                builder.Append('[');
                for (var i = 0; i < array.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    Write(array[i], builder);
                }

                builder.Append(']');
                break;
            default:
                builder.Append(node.ToJsonString(JsonOptions));
                break;
        }
    }
}
