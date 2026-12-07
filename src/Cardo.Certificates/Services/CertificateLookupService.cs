using System.Security.Cryptography;
using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Models;
using Cardo.Certificates.Security;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Certificates.Services;

/// <summary>证书中心对网关模块的只读查询实现；不暴露写模型。</summary>
public sealed class CertificateLookupService(
    CardoDbContext db,
    CertificateSecretProtector protector) : ICertificateQuery
{
    public async Task<CertificateDescriptor?> FindAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var certificate = await db.Certificates
            .Include(x => x.AcmeIssuer)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        return certificate is null ? null : ToDescriptor(certificate);
    }

    public async Task<IReadOnlyList<CertificateDescriptor>> ListAsync(
        CancellationToken cancellationToken)
    {
        var certificates = await db.Certificates
            .Include(x => x.AcmeIssuer)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return certificates.Select(ToDescriptor).ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, CertificateDescriptor>> FindManyAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, CertificateDescriptor>();
        }

        var certificates = await db.Certificates
            .Include(x => x.AcmeIssuer)
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);

        return certificates.ToDictionary(x => x.Id, ToDescriptor);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<CertificatePairMaterial>>> GetMaterialsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<CertificatePairMaterial>>();
        }

        var certificates = await db.Certificates
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);

        var result = new Dictionary<Guid, IReadOnlyList<CertificatePairMaterial>>();

        foreach (var certificate in certificates)
        {
            var pairs = new List<CertificatePairMaterial>();

            foreach (var material in CertificateMaterialJson.Parse(certificate.Pairs))
            {
                try
                {
                    pairs.Add(new CertificatePairMaterial(
                        material.Cert,
                        protector.UnprotectCertificateKey(material.KeyCiphertext)));
                }
                catch (CryptographicException)
                {
                    throw BusinessErrorException.Conflict(
                        "certificate_key_unreadable",
                        $"证书 {certificate.Name} 的私钥无法解密；请检查 Data Protection 密钥环或重新上传证书。");
                }
            }

            result[certificate.Id] = pairs;
        }

        return result;
    }

    private static CertificateDescriptor ToDescriptor(Certificate certificate)
        => new(
            certificate.Id,
            certificate.Name,
            certificate.Source,
            CertificateLifecycle.EffectiveStatus(certificate, DateTimeOffset.UtcNow),
            certificate.MaterialVersion,
            certificate.NotBefore,
            certificate.ExpiresAt,
            certificate.LastIssuedAt,
            certificate.AcmeIssuerId,
            certificate.AcmeDomains,
            certificate.AutoRenew,
            CertificateLifecycle.WarningDays(certificate),
            CertificateLifecycle.IsIssuanceInProgress(certificate.Status));
}
