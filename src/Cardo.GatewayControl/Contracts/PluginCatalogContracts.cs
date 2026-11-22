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

    /// <summary>请求头映射，值为 header → value；仅 proxy-rewrite 使用。</summary>
    public const string Headers = "headers";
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
    IReadOnlyList<PluginFieldResponse> Fields);

public sealed record PluginCatalogResponse(IReadOnlyList<PluginDefinitionResponse> Plugins);
