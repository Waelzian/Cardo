namespace Cardo.GatewayControl.Contracts;

public sealed record CertificateBindingResponse(
    Guid Id,
    Guid DeploymentId,
    Guid CertificateId,
    string CertificateName,
    string CertificateSource,
    string CertificateStatus,
    DateTimeOffset? CertificateExpiresAt,
    string Name,
    string Usage,
    IReadOnlyList<string> Snis,
    IReadOnlyList<string> SslProtocols,
    bool HasClientCa,
    int ClientDepth,
    int MaterialVersion,
    int AppliedMaterialVersion,
    string Status,
    Guid? SyncReleaseId,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record CertificateBindingSummaryResponse(
    int Total,
    int Server,
    int Client,
    int Pending,
    int Syncing,
    int Applied,
    int Failed,
    int Blocked);

public sealed record CertificateBindingUpsertRequest(
    Guid CertificateId,
    string? Name,
    string Usage,
    IReadOnlyList<string>? Snis,
    IReadOnlyList<string>? SslProtocols,
    string? ClientCa,
    int? ClientDepth,
    bool ClearClientCa = false);

public sealed record UpdateCertificateBindingRequest(
    CertificateBindingUpsertRequest Binding,
    string Version);

public sealed record CertificateBindingUsageReference(
    Guid Id,
    string Name,
    string? ApplicationName,
    IReadOnlyList<string> MatchedHosts);

public sealed record CertificateBindingUsageResponse(
    Guid BindingId,
    bool IssuanceInProgress,
    bool RenewalScheduled,
    IReadOnlyList<CertificateBindingUsageReference> Upstreams,
    IReadOnlyList<CertificateBindingUsageReference> Routes,
    IReadOnlyList<string> UncoveredSnis,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Warnings);
