using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>插件包 manifest 的字段校验；与 CRUD/引用保护分离，便于单独替换导入格式。</summary>
internal static class PluginPackManifest
{
    private static readonly Regex NamePattern = new(
        "^[a-z0-9][a-z0-9-]{0,63}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static PluginPackValues Validate(PluginPackUpsertRequest request)
    {
        var name = (request.Name ?? string.Empty).Trim().ToLowerInvariant();

        if (!NamePattern.IsMatch(name))
        {
            throw BusinessErrorException.Invalid(
                "invalid_plugin_name",
                "插件名只能包含小写字母、数字与连字符，最长 64 个字符。");
        }

        var displayName = GatewayValidation.RequiredText(request.DisplayName, 100, "插件显示名");
        var version = GatewayValidation.RequiredText(request.PackageVersion, 32, "插件版本");
        var category = GatewayValidation.OptionalText(request.Category, 50, "插件分类");
        var description = GatewayValidation.OptionalText(request.Description, 1000, "插件描述");
        var range = GatewayValidation.OptionalText(request.VersionRange, 100, "APISIX 版本范围");
        var docsUrl = GatewayValidation.OptionalText(request.DocsUrl, 500, "文档地址");

        if (docsUrl is not null && !Uri.TryCreate(docsUrl, UriKind.Absolute, out _))
        {
            throw BusinessErrorException.Invalid("invalid_docs_url", "文档地址必须是完整 URL。");
        }

        var schema = ParseRequiredObject(request.Schema, "schema");
        var metadataSchema = ParseOptionalObject(request.MetadataSchema, "metadataSchema");
        var uiSchema = ParseOptionalObject(request.UiSchema, "uiSchema");

        var positions = (request.Positions ?? [])
            .Select(x => x?.Trim() ?? string.Empty)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (positions.Count == 0)
        {
            throw BusinessErrorException.Invalid("plugin_positions_required", "至少需要一个可挂载位置。");
        }

        if (positions.Any(x => x is not (
                PluginPositions.Route or PluginPositions.Global
                or PluginPositions.ConsumerGroup or PluginPositions.Stream)))
        {
            throw BusinessErrorException.Invalid(
                "invalid_plugin_position",
                "位置只能是 route、global、consumer_group 或 stream。");
        }

        var encryptFields = (request.EncryptFields ?? [])
            .Select(x => x?.Trim() ?? string.Empty)
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (encryptFields.Any(x => x.Length > 200))
        {
            throw BusinessErrorException.Invalid("invalid_encrypt_field", "加密字段路径最长 200 个字符。");
        }

        var status = string.IsNullOrWhiteSpace(request.Status)
            ? PluginPackStatuses.Active
            : request.Status.Trim().ToLowerInvariant();

        if (!PluginPackStatuses.IsValid(status))
        {
            throw BusinessErrorException.Invalid("invalid_plugin_pack_status", "插件包状态只能是 active 或 disabled。");
        }

        return new PluginPackValues(
            name,
            displayName,
            version,
            category,
            description,
            schema.ToJsonString(),
            metadataSchema?.ToJsonString(),
            uiSchema?.ToJsonString(),
            positions,
            encryptFields,
            range,
            docsUrl,
            status);
    }

    public static void Apply(GatewayPluginPack row, PluginPackValues values, DateTimeOffset now)
    {
        row.Name = values.Name;
        row.DisplayName = values.DisplayName;
        row.Version = values.Version;
        row.Category = values.Category;
        row.Description = values.Description;
        row.Schema = values.Schema;
        row.MetadataSchema = values.MetadataSchema;
        row.UiSchema = values.UiSchema;
        row.Positions = values.Positions;
        row.EncryptFields = values.EncryptFields;
        row.VersionRange = values.VersionRange;
        row.DocsUrl = values.DocsUrl;
        row.Status = values.Status;
        row.UpdatedAt = now;
    }

    public static string ReadString(JsonObject manifest, string name)
        => manifest[name]?.GetValue<string>()?.Trim() ?? string.Empty;

    public static string? ReadNode(JsonObject manifest, string name)
        => manifest[name]?.ToJsonString();

    public static IReadOnlyList<string>? ReadStrings(JsonObject manifest, string name)
        => manifest[name] is JsonArray array
            ? array.Select(x => x?.GetValue<string>() ?? string.Empty)
                .Where(x => x.Length > 0)
                .ToList()
            : null;

    private static JsonObject ParseRequiredObject(string? json, string label)
    {
        var parsed = ParseOptionalObject(json, label)
                     ?? throw BusinessErrorException.Invalid(
                         $"invalid_plugin_{label}",
                         $"{label} 必须是 JSON 对象。");

        return parsed;
    }

    private static JsonObject? ParseOptionalObject(string? json, string label)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject
                   ?? throw BusinessErrorException.Invalid(
                       $"invalid_plugin_{label}",
                       $"{label} 必须是 JSON 对象。");
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid(
                $"invalid_plugin_{label}",
                $"{label} 不是合法 JSON。");
        }
    }
}

internal sealed record PluginPackValues(
    string Name,
    string DisplayName,
    string Version,
    string? Category,
    string? Description,
    string Schema,
    string? MetadataSchema,
    string? UiSchema,
    List<string> Positions,
    List<string> EncryptFields,
    string? VersionRange,
    string? DocsUrl,
    string Status);
