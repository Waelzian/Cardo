using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record NativeResourceDependencyResponse(string Kind, string ResourceId);

public sealed record NativeResourceResponse(
    string Kind,
    string ResourceId,
    bool Enabled,
    string Source,
    JsonNode Body,
    IReadOnlyList<string> SecretFields,
    IReadOnlyList<NativeResourceDependencyResponse> Dependencies,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    Guid? CreatedBy,
    string? Version);

public sealed record NativeResourceListResponse(
    Guid DeploymentId,
    bool Enabled,
    int PatchCount,
    IReadOnlyList<NativeResourceResponse> Items);

public sealed record CreateNativeResourceRequest(
    string Kind,
    string ResourceId,
    JsonNode? Body,
    IReadOnlyList<string>? SecretFields,
    bool? Enabled);

public sealed record UpdateNativeResourceRequest(
    JsonNode? Body,
    IReadOnlyList<string>? SecretFields,
    bool? Enabled,
    string? Version);

public sealed record ImportNativeResourceRequest(string Kind, string ResourceId);

public sealed record NativeResourceSettingsRequest(bool Enabled, string? Version);

public sealed record NativeResourceSettingsResponse(bool Enabled, int ResourceCount, int PatchCount);

public sealed record NativeResourceWriteResponse(
    NativeResourceResponse Resource,
    IReadOnlyList<string> Warnings,
    bool SchemaValidated);

public sealed record ResourcePatchResponse(
    string Kind,
    string ResourceId,
    JsonNode Patch,
    DateTimeOffset? UpdatedAt,
    Guid? UpdatedBy,
    string? Version);

public sealed record SaveResourcePatchRequest(JsonNode? Patch, string? Version);

public sealed record SaveResourcePatchResponse(
    ResourcePatchResponse Patch,
    IReadOnlyList<string> Warnings,
    bool SchemaValidated);
