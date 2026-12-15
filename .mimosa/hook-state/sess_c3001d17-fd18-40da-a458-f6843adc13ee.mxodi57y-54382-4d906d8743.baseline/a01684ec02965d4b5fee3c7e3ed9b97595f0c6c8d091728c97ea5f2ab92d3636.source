using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Cardo.Certificates.Security;

/// <summary>
/// 证书私钥与 ACME 签发配置的统一加密保护。Purpose 字符串与旧网关实现保持一致，
/// 便于同一 Data Protection 密钥环下继续解密历史密文。
/// </summary>
public sealed class CertificateSecretProtector
{
    public const string CertificatePurpose = "cardo.gateway.certificate-key.v1";
    public const string IssuerPurpose = "cardo.gateway.certificate-issuer.v1";

    private readonly IDataProtector _certificates;
    private readonly IDataProtector _issuers;

    public CertificateSecretProtector(IDataProtectionProvider provider)
    {
        _certificates = provider.CreateProtector(CertificatePurpose);
        _issuers = provider.CreateProtector(IssuerPurpose);
    }

    public string ProtectCertificateKey(string plaintext) => _certificates.Protect(plaintext);

    public string UnprotectCertificateKey(string value) => _certificates.Unprotect(value);

    public string ProtectIssuerSecret(string plaintext) => _issuers.Protect(plaintext);

    public string UnprotectIssuerSecret(string value) => _issuers.Unprotect(value);

    /// <summary>标识用指纹：SHA-256 前 8 字节。</summary>
    public static string Fingerprint(string plaintext)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexString(hash.AsSpan(0, 8)).ToLowerInvariant();
    }

    public static string Hash(string plaintext)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plaintext))).ToLowerInvariant();
}
