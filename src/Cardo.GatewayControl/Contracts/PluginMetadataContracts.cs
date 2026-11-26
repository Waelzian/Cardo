using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

/// <summary>部署级插件元数据：只列已探测、可配置且有 metadata_schema 的插件。</summary>
public sealed record PluginMetadataListResponse(
    Guid DeploymentId,
    DateTimeOffset? ProbedAt,
    IReadOnlyList<PluginMetadataItemResponse> Items);

public sealed record PluginMetadataItemResponse(
    string Plugin,
    string DisplayName,
    string Schema,
    JsonObject? Values,
    DateTimeOffset? UpdatedAt,
    string? Version);

public sealed record PluginMetadataUpsertRequest(
    JsonObject? Values,
    string? Version);
