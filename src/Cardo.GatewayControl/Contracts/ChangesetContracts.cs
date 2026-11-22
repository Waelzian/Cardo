namespace Cardo.GatewayControl.Contracts;

public sealed record ChangesetItem(
    string Kind,
    string Id,
    string Name,
    string Change);

public sealed record CompileIssueResponse(
    string Code,
    string Message,
    string? Kind,
    string? ResourceId,
    string? ResourceName);

public sealed record ChangesetResponse(
    Guid DeploymentId,
    Guid? BaseReleaseId,
    long? BaseVersion,
    int ChangeCount,
    int UpstreamCount,
    int RouteCount,
    int PolicyCount,
    IReadOnlyList<ChangesetItem> Items,
    IReadOnlyList<CompileIssueResponse> Blocking,
    IReadOnlyList<string> Warnings);
