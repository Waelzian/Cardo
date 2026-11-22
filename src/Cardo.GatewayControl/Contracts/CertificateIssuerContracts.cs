using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Contracts;

public sealed record CertificateIssuerResponse(
    Guid Id,
    string Name,
    string Provider,
    string AcmeDirectory,
    string AccountEmail,
    int RenewalLeadDays,
    bool Enabled,
    bool HasCredentials,
    int CertificateCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Version);

public sealed record CertificateIssuerUpsertRequest(
    string Name,
    string Provider,
    string AcmeDirectory,
    string AccountEmail,
    int RenewalLeadDays,
    bool Enabled,
    JsonObject? ProviderCredentials);

public sealed record UpdateCertificateIssuerRequest(
    CertificateIssuerUpsertRequest Issuer,
    string Version);

public sealed record CertificateIssuerTestResponse(bool Ok, string Message);
