namespace Cardo.GatewayControl.Contracts;

public sealed record EnvironmentResponse(
    Guid Id,
    string Name,
    string? Description,
    int SortOrder,
    int DeploymentCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record CreateEnvironmentRequest(
    string Name,
    string? Description,
    int SortOrder);

public sealed record UpdateEnvironmentRequest(
    string Name,
    string? Description,
    int SortOrder,
    string Version);
