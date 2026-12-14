using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Contracts;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Models;
using Cardo.Data;
using Cardo.Data.Entities;

namespace Cardo.Certificates.Services;

internal static class CertificateResponseMapper
{
    public static CertificateResponse ToResponse(
        CardoDbContext db,
        Certificate certificate,
        CertificateOrder? order,
        DateTimeOffset now,
        IReadOnlyList<CertificateTargetBindingInfo> bindings)
    {
        var materials = CertificateMaterialJson.Parse(certificate.Pairs)
            .Select(material => new CertificateMaterialResponse(
                material.Cert,
                material.KeyFingerprint ?? string.Empty))
            .ToList();

        return new CertificateResponse(
            certificate.Id,
            certificate.Name,
            certificate.Source,
            CertificateLifecycle.EffectiveStatus(certificate, now),
            certificate.MaterialVersion,
            materials,
            certificate.AcmeIssuerId,
            certificate.AcmeDomains,
            certificate.AutoRenew,
            certificate.NotBefore,
            certificate.ExpiresAt,
            certificate.LastIssuedAt,
            certificate.LastAttemptAt,
            certificate.RenewalFailures,
            CertificateLifecycle.RenewalLeadDays(certificate),
            CertificateLifecycle.RenewalDueAt(certificate),
            order?.Stage,
            order?.Status,
            certificate.LastError,
            certificate.CreatedAt,
            certificate.UpdatedAt,
            CertificateRowVersion.Read(db, certificate),
            bindings.Select(x => new CertificateBindingSummary(
                x.BindingId,
                x.TargetId,
                x.TargetName,
                x.Usage,
                x.Status,
                x.MaterialVersion,
                x.AppliedMaterialVersion,
                x.LastError,
                x.UpdatedAt)).ToList());
    }
}
