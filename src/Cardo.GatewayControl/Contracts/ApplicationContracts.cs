namespace Cardo.GatewayControl.Contracts;

public sealed record ApplicationResponse(
    Guid Id,
    Guid DeploymentId,
    string Name,
    string? Description,
    string? ResourceIdentifier,
    string? ResourceDisplayName,
    bool Enabled,
    int RouteCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record CreateApplicationRequest(
    string Name,
    string? Description,
    string? ResourceIdentifier,
    bool Enabled);

public sealed record UpdateApplicationRequest(
    string Name,
    string? Description,
    string? ResourceIdentifier,
    bool Enabled,
    string Version);

public sealed record ApplicationDeleteImpact(IReadOnlyList<Guid> RouteIds);
