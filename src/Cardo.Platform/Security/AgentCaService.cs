using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Platform.Security;

/// <summary>
/// 面板级共享代理 CA。网关代理与服务器代理共用 <c>control.agent_ca</c> 单行根证书，
/// 通过不同的 SAN 区分身份：<c>cardo:agent:{id}</c> 与 <c>cardo:server-agent:{id}</c>。
/// 私钥用 Data Protection 加密，purpose 保持 <c>cardo.gateway.agent-ca.v1</c> 以兼容既有密文。
/// </summary>
public sealed class AgentCaService(
    CardoDbContext db,
    IDataProtectionProvider dataProtection,
    AgentCaPemCache caCache,
    IClock clock)
{
    public const string ProtectorPurpose = "cardo.gateway.agent-ca.v1";

    public static readonly TimeSpan RenewalGracePeriod = TimeSpan.FromHours(24);

    private readonly IDataProtector _protector = dataProtection.CreateProtector(ProtectorPurpose);

    // 进程内串行化首次建 CA；多实例并发由唯一键兜底。
    private static readonly SemaphoreSlim CaLock = new(1, 1);

    public async Task<GatewayAgentCa> EnsureCaAsync(CancellationToken cancellationToken)
    {
        var ca = await db.GatewayAgentCas.FirstOrDefaultAsync(
            x => x.Id == GatewayAgentCa.SingletonId,
            cancellationToken);

        if (ca is not null)
        {
            caCache.Set(ca.CertificatePem);
            return ca;
        }

        await CaLock.WaitAsync(cancellationToken);

        try
        {
            ca = await db.GatewayAgentCas.FirstOrDefaultAsync(
                x => x.Id == GatewayAgentCa.SingletonId,
                cancellationToken);

            if (ca is not null)
            {
                caCache.Set(ca.CertificatePem);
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
                PrivateKeyCiphertext = _protector.Protect(key.ExportPkcs8PrivateKeyPem()),
                CreatedAt = now,
            };

            db.GatewayAgentCas.Add(ca);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                caCache.Set(ca.CertificatePem);
                return ca;
            }
            catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
            {
                // 另一个实例已抢先创建：丢弃本地实体并重读。
                db.Entry(ca).State = EntityState.Detached;

                var existing = await db.GatewayAgentCas
                    .AsNoTracking()
                    .FirstAsync(x => x.Id == GatewayAgentCa.SingletonId, cancellationToken);
                caCache.Set(existing.CertificatePem);
                return existing;
            }
        }
        finally
        {
            CaLock.Release();
        }
    }

    /// <summary>用共享 CA 签发客户端证书；SAN 由调用方按身份类型传入。</summary>
    public async Task<(string CertificatePem, DateTimeOffset ExpiresAt, string Serial)> SignClientCertificateAsync(
        string sanUri,
        string csrPem,
        TimeSpan lifetime,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(csrPem))
        {
            throw new InvalidOperationException("缺少 CSR。");
        }

        var ca = await EnsureCaAsync(cancellationToken);
        var now = clock.UtcNow;

        using var caCertificate = X509Certificate2.CreateFromPem(
            ca.CertificatePem,
            _protector.Unprotect(ca.PrivateKeyCiphertext));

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
            throw new InvalidOperationException("CSR 不合法。");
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
        san.AddUri(new Uri(sanUri));
        request.CertificateExtensions.Add(san.Build());

        var serialBytes = RandomNumberGenerator.GetBytes(16);
        serialBytes[0] &= 0x7F;

        using var certificate = request.Create(
            caCertificate,
            now.AddMinutes(-5),
            now.Add(lifetime),
            serialBytes);

        return (
            certificate.ExportCertificatePem(),
            new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero),
            certificate.SerialNumber);
    }

    /// <summary>只校验证书链是否由共享 CA 签发；序列号、撤销与实体状态由业务层校验。</summary>
    public async Task<bool> ValidateChainAsync(
        X509Certificate2? certificate,
        CancellationToken cancellationToken)
    {
        if (certificate is null)
        {
            return false;
        }

        string? caPem;
        if (!caCache.TryGet(out caPem))
        {
            var ca = await db.GatewayAgentCas
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == GatewayAgentCa.SingletonId, cancellationToken);

            if (ca is null)
            {
                return false;
            }

            caPem = ca.CertificatePem;
            caCache.Set(caPem);
        }

        using var caCertificate = X509Certificate2.CreateFromPem(caPem);
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(caCertificate);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        return chain.Build(certificate);
    }

    public async Task<string> GetCaPemAsync(CancellationToken cancellationToken)
    {
        if (caCache.TryGet(out var cached))
        {
            return cached;
        }

        var ca = await EnsureCaAsync(cancellationToken);
        caCache.Set(ca.CertificatePem);
        return ca.CertificatePem;
    }

    public static string GenerateToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

    public static string HashToken(string token)
        => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)))
            .ToLowerInvariant();
}
