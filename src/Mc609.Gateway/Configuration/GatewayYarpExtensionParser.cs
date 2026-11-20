using System.Text.Json;
using Mc609.Shared.Abstractions;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// 解析 <c>yarp</c> JSON 扩展。阶段 4 只允许 metadata；未知键直接拒绝，避免双写与静默丢弃。
/// </summary>
public static class GatewayYarpExtensionParser
{
    public const int MetadataMaxBytes = 4 * 1024;
    public const int YarpMaxBytes = 16 * 1024;

    /// <summary>解析路由或集群的 <c>yarp</c> 对象，只接受 metadata。</summary>
    public static SortedDictionary<string, string> ParseMetadataOnly(
        string? json,
        string entityName)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new SortedDictionary<string, string>(StringComparer.Ordinal);
        }

        if (System.Text.Encoding.UTF8.GetByteCount(json) > YarpMaxBytes)
        {
            throw BusinessErrorException.Invalid(
                "gateway_validation_failed",
                $"{entityName}的 yarp 扩展不能超过 16 KiB。");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid(
                "gateway_validation_failed",
                $"{entityName}的 yarp 扩展不是合法 JSON。");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw BusinessErrorException.Invalid(
                    "gateway_validation_failed",
                    $"{entityName}的 yarp 扩展必须是对象。");
            }

            SortedDictionary<string, string>? metadata = null;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.NameEquals("metadata"))
                {
                    metadata = ParseStringMap(property.Value, entityName);
                    continue;
                }

                throw BusinessErrorException.Invalid(
                    "gateway_validation_failed",
                    $"{entityName}的 yarp 扩展不支持键 {property.Name}；阶段 4 只开放 metadata。");
            }

            metadata ??= new SortedDictionary<string, string>(StringComparer.Ordinal);
            ValidateMetadata(metadata, entityName);
            return metadata;
        }
    }

    /// <summary>目标实例 metadata 是独立 jsonb 列，同样只接受 string → string。</summary>
    public static SortedDictionary<string, string> ParseDestinationMetadata(
        string? json,
        string entityName)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new SortedDictionary<string, string>(StringComparer.Ordinal);
        }

        if (System.Text.Encoding.UTF8.GetByteCount(json) > YarpMaxBytes)
        {
            throw BusinessErrorException.Invalid(
                "gateway_validation_failed",
                $"{entityName}的 metadata 不能超过 16 KiB。");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid(
                "gateway_validation_failed",
                $"{entityName}的 metadata 不是合法 JSON。");
        }

        using (document)
        {
            var metadata = ParseStringMap(document.RootElement, entityName);
            ValidateMetadata(metadata, entityName);
            return metadata;
        }
    }

    private static SortedDictionary<string, string> ParseStringMap(JsonElement element, string entityName)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw BusinessErrorException.Invalid(
                "gateway_validation_failed",
                $"{entityName}的 metadata 必须是 string → string 对象。");
        }

        var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String)
            {
                throw BusinessErrorException.Invalid(
                    "gateway_validation_failed",
                    $"{entityName}的 metadata 键 {property.Name} 的值必须是字符串。");
            }

            map[property.Name] = property.Value.GetString() ?? string.Empty;
        }

        return map;
    }

    private static void ValidateMetadata(SortedDictionary<string, string> metadata, string entityName)
    {
        var size = metadata.Sum(pair => System.Text.Encoding.UTF8.GetByteCount(pair.Key + pair.Value));
        if (size > MetadataMaxBytes)
        {
            throw BusinessErrorException.Invalid(
                "gateway_validation_failed",
                $"{entityName}的 metadata 不能超过 4 KiB。");
        }

        foreach (var key in metadata.Keys)
        {
            // 对 trim 后的键做保留前缀判定，且不区分大小写，堵住 "MC609:"、
            // " mc609:" 这类变体；键本身保持原样存储。
            var trimmed = key.Trim();
            if (trimmed.StartsWith("mc609:", StringComparison.OrdinalIgnoreCase))
            {
                throw BusinessErrorException.Invalid(
                    "gateway_validation_failed",
                    $"{entityName}的 metadata 不能使用保留前缀 mc609:。");
            }
        }
    }
}
