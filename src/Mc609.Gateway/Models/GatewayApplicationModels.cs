namespace Mc609.Gateway.Models;

public sealed record GatewayApplicationSummary(
    Guid Id,
    string Name,
    string DisplayName,
    bool Enabled,
    int RouteCount,
    int BearerRouteCount,
    int SessionRouteCount,
    int PublicRouteCount,
    DateTimeOffset UpdatedAt);

public sealed record GatewayApplicationDetail(
    GatewayApplicationSummary Summary,
    string? Description,
    IReadOnlyList<GatewayRouteSummary> Routes);

public sealed record CreateGatewayApplicationInput(
    string Name,
    string DisplayName,
    string? Description,
    bool Enabled);

public sealed record UpdateGatewayApplicationInput(
    string Name,
    string DisplayName,
    string? Description,
    bool Enabled);

public sealed record GatewayActor(Guid? Id, string? Name, string? Ip);
