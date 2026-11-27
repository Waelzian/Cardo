namespace Cardo.GatewayControl.Contracts;

public sealed record PluginPackResponse(
    Guid Id,
    string Name,
    string DisplayName,
    string PackageVersion,
    string? Category,
    string? Description,
    string Schema,
    string? MetadataSchema,
    string? UiSchema,
    IReadOnlyList<string> Positions,
    IReadOnlyList<string> EncryptFields,
    string? VersionRange,
    string? DocsUrl,
    string Source,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record PluginPackListResponse(IReadOnlyList<PluginPackResponse> Items);

public sealed record PluginPackUpsertRequest(
    string Name,
    string DisplayName,
    string PackageVersion,
    string? Category,
    string? Description,
    string Schema,
    string? MetadataSchema,
    string? UiSchema,
    IReadOnlyList<string>? Positions,
    IReadOnlyList<string>? EncryptFields,
    string? VersionRange,
    string? DocsUrl,
    string? Status,
    string? Version);

public sealed record PluginPackImportRequest(string Manifest, bool Replace);

public sealed record PluginOverrideResponse(
    string PluginName,
    bool Enabled,
    string? DisplayName,
    string? Category,
    IReadOnlyList<string>? Positions,
    string? UiSchema,
    IReadOnlyList<string> EncryptFields,
    bool Trusted,
    string? Notes,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record PluginOverrideUpsertRequest(
    bool Enabled,
    string? DisplayName,
    string? Category,
    IReadOnlyList<string>? Positions,
    string? UiSchema,
    IReadOnlyList<string>? EncryptFields,
    bool Trusted,
    string? Notes,
    string? Version);

public sealed record PluginOverrideListResponse(
    Guid DeploymentId,
    IReadOnlyList<PluginOverrideResponse> Items);
