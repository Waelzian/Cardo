namespace Cardo.GatewayControl.Contracts;

public sealed record DestinationResponse(
    Guid Id,
    Guid ClusterId,
    string Host,
    int Port,
    int Weight,
    bool Enabled,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record ClusterResponse(
    Guid Id,
    Guid DeploymentId,
    string Name,
    string? Description,
    string Scheme,
    string LbType,
    string PassHost,
    string? UpstreamHost,
    decimal ConnectTimeout,
    decimal SendTimeout,
    decimal ReadTimeout,
    int Retries,
    bool HealthCheckEnabled,
    string HealthCheckPath,
    int HealthCheckInterval,
    int HealthCheckTimeout,
    int HealthCheckHealthy,
    int HealthCheckUnhealthy,
    int RouteCount,
    IReadOnlyList<DestinationResponse> Destinations,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record ClusterUpsertRequest(
    string Name,
    string? Description,
    string Scheme,
    string LbType,
    string PassHost,
    string? UpstreamHost,
    decimal ConnectTimeout,
    decimal SendTimeout,
    decimal ReadTimeout,
    int Retries,
    bool HealthCheckEnabled,
    string? HealthCheckPath,
    int HealthCheckInterval,
    int HealthCheckTimeout,
    int HealthCheckHealthy,
    int HealthCheckUnhealthy);

public sealed record UpdateClusterRequest(
    ClusterUpsertRequest Cluster,
    string Version);

public sealed record CreateDestinationRequest(
    string Host,
    int Port,
    int Weight,
    bool Enabled);

public sealed record UpdateDestinationRequest(
    string Host,
    int Port,
    int Weight,
    bool Enabled,
    string Version);
