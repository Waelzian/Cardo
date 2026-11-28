using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 面板级代理 CA 与证书签发。CA 私钥用 Data Protection 加密；
/// 代理证书 90 天有效，续期时旧序列号保留 24 小时过渡。
/// </summary>
public sealed class GatewayAgentCertificateService(
    CardoDbContext db,
    GatewaySecretProtector protector,
    AgentEndpointCertificate endpoint,
    IOptions<GatewayAgentOptions> options,
    IClock clock)
{
    private static readonly TimeSpan CertificateLifetime = TimeSpan.FromDays(90);
    private static readonly TimeSpan RenewalGrace = TimeSpan.FromHours(24);

    public async Task<GatewayAgentCa> EnsureCaAsync(CancellationToken cancellationToken)
    {
        var ca = await db.GatewayAgentCas.FirstOrDefaultAsync(
            x => x.Id == GatewayAgentCa.SingletonId,
            cancellationToken);

        if (ca is not null)
        {
            return ca;
        }

        var now = clock.UtcNow;
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(
            "CN=Cardo Gateway Agent CA",
            key,
            HashAlgorithmName.SHA256);

        request.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(
                X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign,
                true));
        request.CertificateExtensions.Add(
            new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));

        ca = new GatewayAgentCa
        {
            Id = GatewayAgentCa.SingletonId,
            CertificatePem = certificate.ExportCertificatePem(),
            PrivateKeyCiphertext = protector.ProtectAgentCa(key.ExportPkcs8PrivateKeyPem()),
            CreatedAt = now,
        };

        db.GatewayAgentCas.Add(ca);
        await db.SaveChangesAsync(cancellationToken);
        return ca;
    }

    public async Task<(string CertificatePem, DateTimeOffset ExpiresAt, string Serial)> SignAsync(
        Guid agentId,
        string csrPem,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(csrPem))
        {
            throw BusinessErrorException.Invalid("agent_certificate_invalid", "缺少 CSR。");
        }

        var ca = await EnsureCaAsync(cancellationToken);
        var now = clock.UtcNow;

        using var caCertificate = X509Certificate2.CreateFromPem(
            ca.CertificatePem,
            protector.UnprotectAgentCa(ca.PrivateKeyCiphertext));

        CertificateRequest csr;

        try
        {
            csr = CertificateRequest.LoadSigningRequestPem(
                csrPem,
                HashAlgorithmName.SHA256,
                CertificateRequestLoadOptions.Default);
        }
        catch (CryptographicException)
        {
            throw BusinessErrorException.Invalid("agent_certificate_invalid", "CSR 不合法。");
        }

        var request = new CertificateRequest(
            csr.SubjectName,
            csr.PublicKey,
            HashAlgorithmName.SHA256);

        request.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, false));
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(
                new OidCollection { new("1.3.6.1.5.5.7.3.2") },
                false));
        request.CertificateExtensions.Add(
            new X509SubjectKeyIdentifierExtension(request.PublicKey, false));

        var san = new SubjectAlternativeNameBuilder();
        san.AddUri(new Uri($"cardo:agent:{agentId}"));
        request.CertificateExtensions.Add(san.Build());

        var serialBytes = RandomNumberGenerator.GetBytes(16);
        serialBytes[0] &= 0x7F;

        using var certificate = request.Create(
            caCertificate,
            now.AddMinutes(-5),
            now.Add(CertificateLifetime),
            serialBytes);

        return (
            certificate.ExportCertificatePem(),
            new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero),
            certificate.SerialNumber);
    }

    public async Task<GatewayAgent?> ValidateAsync(
        X509Certificate2? certificate,
        CancellationToken cancellationToken)
    {
        if (certificate is null)
        {
            return null;
        }

        var ca = await db.GatewayAgentCas
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == GatewayAgentCa.SingletonId, cancellationToken);

        if (ca is null)
        {
            return null;
        }

        using var caCertificate = X509Certificate2.CreateFromPem(ca.CertificatePem);
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(caCertificate);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        if (!chain.Build(certificate))
        {
            return null;
        }

        var serial = certificate.SerialNumber;
        var now = clock.UtcNow;

        return await db.GatewayAgents.FirstOrDefaultAsync(
            x => x.Status == GatewayAgentStatuses.Active
                 && (x.CertificateSerial == serial
                     || (x.PreviousCertificateSerial == serial
                         && x.PreviousCertificateExpiresAt > now)),
            cancellationToken);
    }

    public async Task<string> GetCaPemAsync(CancellationToken cancellationToken)
    {
        var ca = await EnsureCaAsync(cancellationToken);
        return ca.CertificatePem;
    }

    public AgentEnrollmentInfoResponse GetEnrollmentInfo()
        => new(
            options.Value.PublicUrl,
            endpoint.Sha256,
            endpoint.Pem);

    public static string GenerateToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    public static string HashToken(string token)
        => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)))
            .ToLowerInvariant();

    public static TimeSpan RenewalGracePeriod => RenewalGrace;
}
