using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record DriftItemResponse(
    string Kind,
    string ResourceId,
    string Type,
    string? ExpectedHash,
    string? ObservedHash,
    long? ModifiedIndex,
    Guid? EnvironmentId = null);

public sealed record DriftReportResponse(
    Guid Id,
    Guid DeploymentId,
    Guid? ReleaseId,
    string Status,
    DateTimeOffset DetectedAt,
    DateTimeOffset? ResolvedAt,
    string? Summary,
    IReadOnlyList<DriftItemResponse> Items,
    string ConvergenceState);

public sealed record ReconcileRunResponse(
    Guid Id,
    Guid DeploymentId,
    Guid? ReleaseId,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorSummary,
    JsonArray Steps);

public sealed record DriftDispositionResponse(
    Guid Id,
    Guid DeploymentId,
    string Kind,
    string ResourceId,
    string ItemType,
    string ObservedHash,
    string Action,
    string? Note,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset CreatedAt,
    string? CreatedByName,
    DateTimeOffset? RevokedAt);

public sealed record CreateDriftDispositionRequest(
    string Kind,
    string ResourceId,
    string ItemType,
    string ObservedHash,
    string Action,
    string? Note,
    DateTimeOffset? ExpiresAt);

public sealed record FixDriftItemRequest(
    string Kind,
    string ResourceId,
    string ItemType,
    string ObservedHash,
    bool DeleteOrphan = false);

public sealed record DriftFixResponse(
    bool Ok,
    string Mode,
    string? RunStatus,
    string? Error);

public sealed record DriftCheckResponse(
    DateTimeOffset CheckedAt,
    bool Ok,
    bool HasDrift,
    string? Summary,
    string? Error);
