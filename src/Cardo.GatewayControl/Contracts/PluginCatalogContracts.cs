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

    /// <summary>数字或变量字符串（如 $remote_addr 同级的数值变量）。</summary>
    public const string NumberOrVariable = "number_or_variable";

    /// <summary>字符串列表，或单个通配符 *。</summary>
    public const string StringListOrWildcard = "string_list_or_wildcard";

    /// <summary>复杂对象或数组，按原始 JSON 编辑并由 APISIX schema 兜底。</summary>
    public const string Json = "json";

    /// <summary>必须是 JSON 对象（映射/配置块）。</summary>
    public const string JsonObject = "json_object";

    /// <summary>必须是 JSON 数组（规则列表/节点列表）。</summary>
    public const string JsonArray = "json_array";
}

public sealed record PluginFieldResponse(
    string Name,
    string Type,
    bool Required,
    string? Description,
    IReadOnlyList<string>? EnumValues,
    double? Min,
    double? Max,
    object? Default,
    string? DependsOn,
    IReadOnlyList<string>? DependsOnValues);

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
    string FormMode,
    IReadOnlyList<string> SecretFields,
    bool Available = true,
    bool Trusted = false,
    string? Warning = null,
    string Source = "typed",
    bool Overridden = false,
    string? AuthPlane = null,
    string? GeneratedBy = null,
    string? RequiresCredentialType = null);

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
    IReadOnlyList<AuthPluginResponse> IdentityCovered,
    IReadOnlyList<CredentialTypeResponse> CredentialTypes);

public sealed record SchemaPluginResponse(
    string Name,
    IReadOnlyList<string> Positions,
    bool HasMetadataSchema,
    bool IsStream,
    bool RequiresConsumer,
    bool RequiresApiKeyAuth,
    string? RequiredUpstreamScheme,
    IReadOnlyList<string> SecretFields,
    bool Available = true,
    bool Trusted = false,
    string? Warning = null,
    string Source = "detected",
    bool Overridden = false,
    string? AuthPlane = null,
    string? GeneratedBy = null,
    string? RequiresCredentialType = null);

public sealed record AuthPluginResponse(string Name, string CoveredBy);

/// <summary>原生消费者凭据类型：type 是 APISIX 认证插件名，schema 是该插件的 consumer_schema。</summary>
public sealed record CredentialTypeResponse(
    string Type,
    string DisplayName,
    string Schema,
    IReadOnlyList<string> SecretFields,
    string? IdentityField);

public sealed record PluginSchemaResponse(string Name, string Schema);
