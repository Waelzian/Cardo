using System.Text.Json;

namespace Mc609.Management.Contracts;

public sealed record GatewayRouteResponse(
    Guid Id,
    Guid ApplicationId,
    string ApplicationName,
    Guid ClusterId,
    string ClusterName,
    string ClusterDisplayName,
    string Name,
    string DisplayName,
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyList<string> RequiredScopes,
    bool StripAuthorization,
    IReadOnlyList<string> Hosts,
    string? PathPrefix,
    string? PathPattern,
    bool StripPrefix,
    IReadOnlyList<string> Methods,
    int Order,
    bool Enabled,
    DateTimeOffset UpdatedAt,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record CreateGatewayRouteRequest(
    string Name,
    string DisplayName,
    Guid ClusterId,
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyList<string>? RequiredScopes,
    bool StripAuthorization,
    IReadOnlyList<string>? Hosts,
    string? PathPrefix,
    string? PathPattern,
    bool StripPrefix,
    IReadOnlyList<string>? Methods,
    int Order,
    Dictionary<string, string>? Metadata,
    JsonElement? Yarp,
    bool Enabled);

public sealed record UpdateGatewayRouteRequest(
    string Name,
    string DisplayName,
    Guid ClusterId,
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyList<string>? RequiredScopes,
    bool StripAuthorization,
    IReadOnlyList<string>? Hosts,
    string? PathPrefix,
    string? PathPattern,
    bool StripPrefix,
    IReadOnlyList<string>? Methods,
    int Order,
    Dictionary<string, string>? Metadata,
    JsonElement? Yarp,
    bool Enabled);
