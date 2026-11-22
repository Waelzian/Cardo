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
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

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
