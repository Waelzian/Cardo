namespace Cardo.GatewayControl.Contracts;

public sealed record CertificatePairRequest(string Cert, string Key);

public sealed record CertificateMaterialResponse(
    string Cert,
    string KeyFingerprint);

public sealed record CertificateResponse(
    Guid Id,
    Guid DeploymentId,
    string Name,
    string Usage,
    string Source,
    bool SystemManaged,
    IReadOnlyList<string> Snis,
    IReadOnlyList<string> SslProtocols,
    bool HasClientCa,
    int ClientDepth,
    IReadOnlyList<CertificateMaterialResponse> Materials,
    Guid? AcmeIssuerId,
    IReadOnlyList<string> AcmeDomains,
    bool AutoRenew,
    string Status,
    DateTimeOffset? NotBefore,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? LastIssuedAt,
    DateTimeOffset? LastAttemptAt,
    int RenewalFailures,
    int? RenewalLeadDays,
    DateTimeOffset? RenewalDueAt,
    string? IssuanceStage,
    string? IssuanceOrderStatus,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record CertificateSummaryResponse(
    int Total,
    int Server,
    int Client,
    int Attention,
    int Expiring,
    int Expired,
    int Failed,
    int SyncFailed,
    int Issuing,
    int SyncPending);

public sealed record CertificateUsageReference(
    Guid Id,
    string Name,
    string? ApplicationName,
    IReadOnlyList<string> MatchedHosts);

public sealed record CertificateUsageResponse(
    Guid CertificateId,
    bool IssuanceInProgress,
    bool RenewalScheduled,
    IReadOnlyList<CertificateUsageReference> Upstreams,
    IReadOnlyList<CertificateUsageReference> Routes,
    IReadOnlyList<string> UncoveredSnis,
    IReadOnlyList<string> Blockers,
    IReadOnlyList<string> Warnings);

public sealed record CertificateUpsertRequest(
    string Name,
    string Usage,
    string? Source,
    IReadOnlyList<CertificatePairRequest>? Pairs,
    IReadOnlyList<string>? Snis,
    IReadOnlyList<string>? SslProtocols,
    string? ClientCa,
    int? ClientDepth,
    Guid? AcmeIssuerId,
    IReadOnlyList<string>? AcmeDomains,
    bool AutoRenew);

public sealed record UpdateCertificateRequest(
    CertificateUpsertRequest Certificate,
    string Version);
