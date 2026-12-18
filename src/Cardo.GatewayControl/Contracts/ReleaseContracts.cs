using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record ReleaseStepResponse(
    Guid Id,
    int Sequence,
    string Phase,
    string Action,
    string? Kind,
    string? ResourceId,
    string? Before,
    string? After,
    int? HttpStatus,
    string? Error,
    string? CompensationStatus,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt);

public sealed record ReleaseSummary(
    Guid Id,
    Guid DeploymentId,
    Guid? SnapshotId,
    long? Version,
    string Status,
    string Source,
    string Scope,
    Guid? ScopeEnvironmentId,
    Guid? TargetReleaseId,
    Guid? PreviousReleaseId,
    int ChangeCount,
    string? Note,
    string? FailureSummary,
    string? ExecutorId,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy,
    string? CreatedByName,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? CancelRequestedAt,
    Guid? RetryOf);

public sealed record ReleaseDetail(
    ReleaseSummary Summary,
    JsonObject Diff,
    JsonObject Validation,
    IReadOnlyList<ReleaseStepResponse> Steps);

public sealed record CreateReleaseRequest(string? Note);

public sealed record RollbackRequest(string? Note);

public sealed record RetryReleaseRequest(string? Note);

public sealed record PrecheckResponse(
    bool CanPublish,
    IReadOnlyList<CompileIssueResponse> Blocking,
    IReadOnlyList<string> Warnings,
    string? ApisixVersion,
    int PluginCount,
    bool AdminKeyValid,
    bool ViewerKeyValid,
    DateTimeOffset CheckedAt);
