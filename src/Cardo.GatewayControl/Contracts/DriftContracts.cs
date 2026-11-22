using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record DriftItemResponse(
    string Kind,
    string ResourceId,
    string Type,
    string? ExpectedHash,
    string? ObservedHash,
    long? ModifiedIndex);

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
