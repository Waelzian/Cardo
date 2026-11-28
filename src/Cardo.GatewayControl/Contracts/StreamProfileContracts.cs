namespace Cardo.GatewayControl.Contracts;

public sealed record StreamListenerRequest(string Protocol, int Port, bool Tls, bool TlsPassthrough);

public sealed record StreamProfileResponse(
    Guid DeploymentId,
    IReadOnlyList<StreamListenerRequest> Listeners,
    int Revision,
    string Status,
    int? AppliedRevision,
    DateTimeOffset? AppliedAt,
    string? LastError,
    string? Version);

public sealed record StreamProfileUpdateRequest(
    IReadOnlyList<StreamListenerRequest> Listeners,
    string? Version);

public sealed record StreamProfileApplyResponse(
    Guid DeploymentId,
    int Revision,
    string Status,
    IReadOnlyList<Guid> CommandIds);
