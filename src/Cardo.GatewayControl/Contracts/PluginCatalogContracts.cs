namespace Cardo.GatewayControl.Contracts;

public static class PluginFieldTypes
{
    public const string Number = "number";
    public const string Integer = "integer";
    public const string Boolean = "boolean";
    public const string Text = "text";
    public const string Enum = "enum";
    public const string StringList = "string_list";
    public const string IntList = "int_list";

    /// <summary>请求头映射，值为 header → value；仅代理改写类插件使用。</summary>
    public const string Headers = "headers";

    /// <summary>复杂对象或数组，按原始 JSON 编辑并由 APISIX schema 兜底。</summary>
    public const string Json = "json";
}

public sealed record PluginFieldResponse(
    string Name,
    string Type,
    bool Required,
    string? Description,
    IReadOnlyList<string>? EnumValues,
    double? Min,
    double? Max,
    object? Default);

public sealed record PluginDefinitionResponse(
    string Name,
    string DisplayName,
    string Description,
    IReadOnlyList<PluginFieldResponse> Fields,
    IReadOnlyList<string> Positions,
    bool RequiresConsumer,
    bool RequiresApiKeyAuth,
    string? RequiredUpstreamScheme,
    bool HasMetadataSchema,
    string FormMode);

public sealed record PluginCatalogResponse(IReadOnlyList<PluginDefinitionResponse> Plugins);

/// <summary>部署级插件目录：类型化、schema 驱动、拒绝与身份插件清单。</summary>
public sealed record DeploymentPluginCatalogResponse(
    Guid DeploymentId,
    string? ApisixVersion,
    string? CatalogHash,
    DateTimeOffset? UpdatedAt,
    int HttpPluginCount,
    int StreamPluginCount,
    IReadOnlyList<PluginDefinitionResponse> Typed,
    IReadOnlyList<SchemaPluginResponse> SchemaDriven,
    IReadOnlyList<string> StreamPlugins,
    IReadOnlyList<string> Rejected,
    IReadOnlyList<AuthPluginResponse> IdentityCovered);

public sealed record SchemaPluginResponse(
    string Name,
    IReadOnlyList<string> Positions,
    bool HasMetadataSchema,
    bool IsStream);

public sealed record AuthPluginResponse(string Name, string CoveredBy);

public sealed record PluginSchemaResponse(string Name, string Schema);
