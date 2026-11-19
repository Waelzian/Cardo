using System.Text.Json;

namespace Mc609.Management.Contracts;

public sealed record GatewayClusterSummaryResponse(
    Guid Id,
    string Name,
    string DisplayName,
    bool Enabled,
    int DestinationCount,
    int EnabledDestinationCount,
    int ReferencedRouteCount,
    DateTimeOffset UpdatedAt);

public sealed record GatewayDestinationResponse(
    Guid Id,
    Guid ClusterId,
    string Name,
    string Address,
    string? Host,
    bool Enabled,
    DateTimeOffset UpdatedAt,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record GatewayClusterReferenceResponse(
    Guid ApplicationId,
    string ApplicationName,
    string ApplicationDisplayName,
    Guid RouteId,
    string RouteName,
    string RouteDisplayName,
    string Protection,
    string? ResourceIdentifier);

public sealed record GatewayClusterDetailResponse(
    GatewayClusterSummaryResponse Summary,
    string? Description,
    IReadOnlyDictionary<string, string> Metadata,
    IReadOnlyList<GatewayDestinationResponse> Destinations,
    IReadOnlyList<GatewayClusterReferenceResponse> References);

public sealed record CreateGatewayClusterRequest(
    string Name,
    string DisplayName,
    string? Description,
    bool Enabled,
    Dictionary<string, string>? Metadata,
    JsonElement? Yarp);

public sealed record UpdateGatewayClusterRequest(
    string Name,
    string DisplayName,
    string? Description,
    bool Enabled,
    Dictionary<string, string>? Metadata,
    JsonElement? Yarp);

public sealed record CreateGatewayDestinationRequest(
    string Name,
    string Address,
    string? Host,
    bool Enabled,
    Dictionary<string, string>? Metadata);

public sealed record UpdateGatewayDestinationRequest(
    string Name,
    string Address,
    string? Host,
    bool Enabled,
    Dictionary<string, string>? Metadata);
