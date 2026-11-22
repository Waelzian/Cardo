using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record RouteResponse(
    Guid Id,
    Guid DeploymentId,
    Guid ApplicationId,
    string ApplicationName,
    string Name,
    string? Description,
    IReadOnlyList<string> Hosts,
    string Path,
    string PathType,
    IReadOnlyList<string> Methods,
    int Priority,
    string Protection,
    IReadOnlyList<string> RequiredScopes,
    Guid UpstreamClusterId,
    string UpstreamClusterName,
    JsonObject Plugins,
    bool Enabled,
    IReadOnlyList<string> Warnings,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record RouteUpsertRequest(
    Guid ApplicationId,
    string Name,
    string? Description,
    IReadOnlyList<string>? Hosts,
    string Path,
    string PathType,
    IReadOnlyList<string>? Methods,
    int Priority,
    string Protection,
    IReadOnlyList<string>? RequiredScopes,
    Guid UpstreamClusterId,
    JsonObject? Plugins,
    bool Enabled);

public sealed record UpdateRouteRequest(
    RouteUpsertRequest Route,
    string Version);
