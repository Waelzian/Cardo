namespace Cardo.GatewayControl.Contracts;

public sealed record PluginPackVersionSummary(
    Guid Id,
    string Version,
    string Status,
    string SignatureStatus,
    bool HasArchive,
    DateTimeOffset UploadedAt,
    DateTimeOffset? ApprovedAt);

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
    string? Version,
    Guid? CurrentVersionId,
    string? SignatureStatus,
    bool HasArchive,
    IReadOnlyList<PluginPackVersionSummary> Versions);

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

public sealed record PluginPackVersionResponse(
    Guid Id,
    Guid PackId,
    string Name,
    string DisplayName,
    string Version,
    string Status,
    string SignatureStatus,
    string? SigningKeyId,
    string? ArchiveSha256,
    long? ArchiveSize,
    bool HasArchive,
    string Manifest,
    DateTimeOffset UploadedAt,
    DateTimeOffset? ApprovedAt,
    IReadOnlyList<string> Warnings);

public sealed record PluginPackVersionListResponse(
    Guid PackId,
    string Name,
    IReadOnlyList<PluginPackVersionResponse> Items);

public sealed record PluginSigningKeyResponse(
    Guid Id,
    string KeyId,
    string Name,
    string Algorithm,
    string PublicKey,
    bool Enabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset? DisabledAt);

public sealed record PluginSigningKeyListResponse(IReadOnlyList<PluginSigningKeyResponse> Items);

public sealed record PluginSigningKeyCreateRequest(string KeyId, string Name, string PublicKey);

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
