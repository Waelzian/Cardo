namespace Cardo.GatewayControl.Contracts;

public sealed record CredentialSummary(
    string AdminKeyFingerprint,
    string ViewerKeyFingerprint,
    DateTimeOffset UpdatedAt);

public sealed record DeploymentSummary(
    Guid Id,
    Guid EnvironmentId,
    string EnvironmentName,
    string Name,
    string AdminUrl,
    string? ApisixVersion,
    string? PluginInventoryHash,
    string LastHealthStatus,
    int? LastHealthLatencyMs,
    string? LastHealthError,
    DateTimeOffset? LastHealthAt,
    Guid? TargetReleaseId,
    Guid? AppliedReleaseId,
    int SortOrder,
    int ApplicationCount,
    int RouteCount,
    int ClusterCount,
    CredentialSummary? Credential,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record DeploymentDetail(
    DeploymentSummary Summary,
    int DestinationCount,
    long? LatestSnapshotVersion,
    string? LatestReleaseStatus);

public sealed record CreateDeploymentRequest(
    string Name,
    string AdminUrl,
    string AdminKey,
    string ViewerKey,
    int SortOrder);

public sealed record UpdateDeploymentRequest(
    string Name,
    string AdminUrl,
    int SortOrder,
    string Version);

public sealed record UpdateCredentialsRequest(
    string AdminKey,
    string ViewerKey);

public sealed record DeploymentProbeResponse(
    string HealthStatus,
    int? StatusCode,
    long LatencyMs,
    string? Version,
    bool AdminKeyValid,
    bool ViewerKeyValid,
    int PluginCount,
    string? Error,
    DateTimeOffset CheckedAt);

public sealed record CloneRequest(Guid TargetDeploymentId);

public sealed record CloneResponse(
    Guid SourceDeploymentId,
    Guid TargetDeploymentId,
    int Applications,
    int Routes,
    int Clusters,
    int Destinations);
