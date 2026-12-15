using Cardo.Certificates.Abstractions;

namespace Cardo.Certificates.Contracts;

public sealed record CertificatePairRequest(string Cert, string Key);

public sealed record CertificateMaterialResponse(
    string Cert,
    string KeyFingerprint);

public sealed record CertificateBindingSummary(
    Guid BindingId,
    Guid TargetId,
    string TargetName,
    string Usage,
    string Status,
    int MaterialVersion,
    int AppliedMaterialVersion,
    string? LastError,
    DateTimeOffset UpdatedAt);

public sealed record CertificateResponse(
    Guid Id,
    string Name,
    string Source,
    string Status,
    int MaterialVersion,
    IReadOnlyList<CertificateMaterialResponse> Materials,
    Guid? AcmeIssuerId,
    IReadOnlyList<string> AcmeDomains,
    bool AutoRenew,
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
    string? Version,
    IReadOnlyList<CertificateBindingSummary> Bindings);

public sealed record CertificateSummaryResponse(
    int Total,
    int Attention,
    int Expiring,
    int Expired,
    int Failed,
    int Issuing,
    int Bindings,
    int BindingFailed,
    int BindingBlocked);

public sealed record CertificateUpsertRequest(
    string Name,
    string? Source,
    IReadOnlyList<CertificatePairRequest>? Pairs,
    Guid? AcmeIssuerId,
    IReadOnlyList<string>? AcmeDomains,
    bool AutoRenew);

public sealed record UpdateCertificateRequest(
    CertificateUpsertRequest Certificate,
    string Version);

public sealed record CertificateBindingListResponse(
    IReadOnlyList<CertificateBindingSummary> Items);
