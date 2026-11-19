namespace Mc609.Gateway.Models;

public sealed record GatewayClusterSummary(
    Guid Id,
    string Name,
    string DisplayName,
    bool Enabled,
    int DestinationCount,
    int EnabledDestinationCount,
    int ReferencedRouteCount,
    DateTimeOffset UpdatedAt);

public sealed record GatewayDestinationSummary(
    Guid Id,
    Guid ClusterId,
    string Name,
    string Address,
    string? Host,
    bool Enabled,
    DateTimeOffset UpdatedAt,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record GatewayClusterDetail(
    GatewayClusterSummary Summary,
    string? Description,
    IReadOnlyDictionary<string, string> Metadata,
    IReadOnlyList<GatewayDestinationSummary> Destinations,
    IReadOnlyList<GatewayRouteReference> References);

public sealed record CreateGatewayClusterInput(
    string Name,
    string DisplayName,
    string? Description,
    bool Enabled,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record UpdateGatewayClusterInput(
    string Name,
    string DisplayName,
    string? Description,
    bool Enabled,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record CreateGatewayDestinationInput(
    string Name,
    string Address,
    string? Host,
    bool Enabled,
    IReadOnlyDictionary<string, string> Metadata);

public sealed record UpdateGatewayDestinationInput(
    string Name,
    string Address,
    string? Host,
    bool Enabled,
    IReadOnlyDictionary<string, string> Metadata);
