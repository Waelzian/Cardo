using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Certificates.Models;
using Cardo.Data.Entities;

internal static class SimulatorCertificates
{
    public static (string CertPem, string KeyPem, DateTimeOffset NotBefore, DateTimeOffset NotAfter) Create(
        CertificateSeed seed)
    {
        using var rsa = RSA.Create(2048);
        var subject = new X500DistinguishedName($"CN={seed.CommonName}");
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment,
            critical: false));

        var usageOid = seed.Usage == CertificateUsages.Client
            ? "1.3.6.1.5.5.7.3.2"
            : "1.3.6.1.5.5.7.3.1";
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new(usageOid) },
            critical: false));

        if (seed.Snis.Count > 0)
        {
            var alternatives = new SubjectAlternativeNameBuilder();
            foreach (var sni in seed.Snis)
            {
                alternatives.AddDnsName(sni);
            }

            request.CertificateExtensions.Add(alternatives.Build());
        }

        var notBefore = DateTimeOffset.UtcNow.AddDays(-1);
        var notAfter = DateTimeOffset.UtcNow.AddDays(seed.ValidDays);
        using var certificate = request.CreateSelfSigned(notBefore, notAfter);

        return (
            certificate.ExportCertificatePem(),
            rsa.ExportPkcs8PrivateKeyPem(),
            notBefore,
            notAfter);
    }
}
