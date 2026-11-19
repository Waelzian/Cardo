namespace Mc609.Management.Contracts;

public sealed record GatewayApplicationSummaryResponse(
    Guid Id,
    string Name,
    string DisplayName,
    bool Enabled,
    int RouteCount,
    int BearerRouteCount,
    int SessionRouteCount,
    int PublicRouteCount,
    DateTimeOffset UpdatedAt);

public sealed record GatewayApplicationDetailResponse(
    GatewayApplicationSummaryResponse Summary,
    string? Description,
    IReadOnlyList<GatewayRouteResponse> Routes);

public sealed record CreateGatewayApplicationRequest(
    string Name,
    string DisplayName,
    string? Description,
    bool Enabled);

public sealed record UpdateGatewayApplicationRequest(
    string Name,
    string DisplayName,
    string? Description,
    bool Enabled);
