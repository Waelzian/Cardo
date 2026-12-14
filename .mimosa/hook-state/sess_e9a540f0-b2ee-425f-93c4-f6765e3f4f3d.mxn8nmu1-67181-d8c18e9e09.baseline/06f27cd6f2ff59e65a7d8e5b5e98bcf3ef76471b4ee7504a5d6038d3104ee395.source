namespace Cardo.GatewayControl.Contracts;

public sealed record UnsafePluginStatusResponse(
    Guid DeploymentId,
    bool Enabled,
    IReadOnlyList<UnsafePluginRequestResponse> Requests);

public sealed record UnsafePluginRequestResponse(
    Guid Id,
    string Status,
    Guid RequestedBy,
    string RequestedByName,
    DateTimeOffset RequestedAt,
    Guid? ApprovedBy,
    string? ApprovedByName,
    DateTimeOffset? ApprovedAt,
    string? Note);

public sealed record UnsafePluginRequestCreate(string? Note);

public sealed record UnsafePluginApproveRequest(Guid RequestId);
