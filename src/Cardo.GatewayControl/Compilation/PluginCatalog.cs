using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 类型化插件目录：约 24 个高频插件由我们定义字段、类型、枚举与安全默认值。
/// 复杂嵌套字段用 json 类型保留原始对象，但仍受服务端基础校验与 APISIX schema 兜底。
/// </summary>
public static partial class PluginCatalog
{
    public static readonly IReadOnlyList<PluginDefinition> Plugins =
    [
        ..TrafficPlugins,
        ..PolicyPlugins,
    ];

    private static readonly IReadOnlyDictionary<string, PluginDefinition> ByName =
        Plugins.ToDictionary(x => x.Name, StringComparer.Ordinal);

    public static PluginDefinition? Find(string name) => ByName.GetValueOrDefault(name);

    public static PluginCatalogResponse ToResponse()
        => new(Plugins.Select(x => ToDefinitionResponse(x)).ToList());

    /// <summary>类型化目录响应；传入部署 schema 时补齐 encrypt_fields 与 metadata 标记。</summary>
    public static PluginDefinitionResponse ToDefinitionResponse(
        PluginDefinition plugin,
        System.Text.Json.Nodes.JsonObject? schema = null,
        bool? hasMetadataSchema = null,
        bool available = true,
        bool trusted = false,
        string? warning = null,
        string source = "typed",
        bool overridden = false,
        string? authPlane = null,
        string? generatedBy = null,
        string? requiresCredentialType = null)
        => new(
            plugin.Name,
            plugin.DisplayName,
            plugin.Description,
            plugin.Fields.Select(field => new PluginFieldResponse(
                field.Name,
                field.Type,
                field.Required,
                field.Description,
                field.EnumValues,
                field.Min,
                field.Max,
                field.Default,
                field.DependsOn,
                field.DependsOnValues)).ToList(),
            plugin.Positions,
            plugin.RequiresConsumer,
            plugin.RequiresApiKeyAuth,
            plugin.RequiredUpstreamScheme,
            hasMetadataSchema ?? plugin.HasMetadataSchema,
            PluginFormModes.Typed,
            PluginSupport.EncryptFields(plugin.Name, schema),
            available,
            trusted,
            warning,
            source,
            overridden,
            authPlane,
            generatedBy,
            requiresCredentialType);

    private static PluginDefinition Row(
        string name,
        string displayName,
        string description,
        IReadOnlyList<PluginField> fields,
        IReadOnlyList<string>? positions = null,
        bool requiresConsumer = false,
        bool requiresApiKeyAuth = false,
        string? requiredUpstreamScheme = null,
        bool hasMetadataSchema = false)
        => new(
            name,
            displayName,
            description,
            fields,
            positions ?? [PluginPositions.Route, PluginPositions.Global, PluginPositions.ConsumerGroup],
            requiresConsumer,
            requiresApiKeyAuth,
            requiredUpstreamScheme,
            hasMetadataSchema);

    private static PluginField Number(
        string name,
        bool required = false,
        double? min = null,
        double? max = null,
        double? defaultValue = null,
        string? description = null)
        => new(name, PluginFieldTypes.Number, required, description, null, min, max, defaultValue);

    private static PluginField NumberOrVariable(
        string name,
        bool required = false,
        double? min = null,
        double? max = null,
        string? description = null)
        => new(
            name,
            PluginFieldTypes.NumberOrVariable,
            required,
            description,
            null,
            min,
            max,
            null);

    private static PluginField Integer(
        string name,
        bool required = false,
        double? min = null,
        double? max = null,
        int? defaultValue = null,
        string? description = null)
        => new(name, PluginFieldTypes.Integer, required, description, null, min, max, defaultValue);

    private static PluginField Boolean(string name, bool? defaultValue = null, string? description = null)
        => new(name, PluginFieldTypes.Boolean, false, description, null, null, null, defaultValue);

    private static PluginField Text(
        string name,
        bool required = false,
        string? defaultValue = null,
        string? description = null)
        => new(name, PluginFieldTypes.Text, required, description, null, null, null, defaultValue);

    private static PluginField Enum(
        string name,
        IReadOnlyList<string> values,
        bool required = false,
        string? defaultValue = null,
        string? description = null)
        => new(name, PluginFieldTypes.Enum, required, description, values, null, null, defaultValue);

    private static PluginField StringList(
        string name,
        bool required = false,
        string? description = null)
        => new(name, PluginFieldTypes.StringList, required, description, null, null, null, null);

    private static PluginField StringListOrWildcard(
        string name,
        string? description = null)
        => new(
            name,
            PluginFieldTypes.StringListOrWildcard,
            false,
            description,
            null,
            null,
            null,
            null);

    private static PluginField IntList(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.IntList, required, description, null, null, null, null);

    private static PluginField Headers(string name, string? description = null)
        => new(name, PluginFieldTypes.Headers, false, description, null, null, null, null);

    private static PluginField Json(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.Json, required, description, null, null, null, null);

    private static PluginField JsonArrayField(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.JsonArray, required, description, null, null, null, null);

    private static PluginField JsonObjectField(string name, bool required = false, string? description = null)
        => new(name, PluginFieldTypes.JsonObject, required, description, null, null, null, null);

    /// <summary>字段只在另一个字段取指定值时显示；服务端仍由 APISIX schema 校验条件必填。</summary>
    private static PluginField When(PluginField field, string dependsOn, params string[] values)
        => field with { DependsOn = dependsOn, DependsOnValues = values };
}

public static class PluginPositions
{
    public const string Route = "route";
    public const string Global = "global";
    public const string ConsumerGroup = "consumer_group";
    public const string Stream = "stream";
}

public static class PluginFormModes
{
    public const string Typed = "typed";
    public const string Schema = "schema";
    public const string ReadOnly = "readonly";
}

public sealed record PluginDefinition(
    string Name,
    string DisplayName,
    string Description,
    IReadOnlyList<PluginField> Fields,
    IReadOnlyList<string> Positions,
    bool RequiresConsumer,
    bool RequiresApiKeyAuth,
    string? RequiredUpstreamScheme,
    bool HasMetadataSchema);

public sealed record PluginField(
    string Name,
    string Type,
    bool Required,
    string? Description,
    IReadOnlyList<string>? EnumValues,
    double? Min,
    double? Max,
    object? Default,
    string? DependsOn = null,
    IReadOnlyList<string>? DependsOnValues = null);
