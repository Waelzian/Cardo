using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Certificates.Contracts;
using Cardo.Certificates.Security;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.Certificates.Infrastructure;

/// <summary>证书中心保存期规则：名称、来源、ACME 域名与材料配对；SNI/用途属于网关绑定。</summary>
public static class CertificateRules
{
    public static CertificateValues Validate(CertificateUpsertRequest request, bool isCreate)
    {
        var name = CertificateValidation.RequiredText(request.Name, 100, "证书名称");

        var source = string.IsNullOrWhiteSpace(request.Source)
            ? CertificateSources.Manual
            : request.Source.Trim().ToLowerInvariant();

        if (!CertificateSources.IsValid(source))
        {
            throw BusinessErrorException.Invalid("invalid_certificate_source", "证书来源只能是 manual 或 acme。");
        }

        var domains = (request.AcmeDomains ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (domains.Any(x => !CertificateValidation.IsCertificateHostname(x)))
        {
            throw BusinessErrorException.Invalid("invalid_acme_domain", "ACME 域名必须是合法主机名（可带 *. 通配）。");
        }

        IReadOnlyList<CertificateMaterialPair>? pairs = null;

        if (source == CertificateSources.Manual)
        {
            if (request.Pairs is null || request.Pairs.Count == 0)
            {
                if (isCreate)
                {
                    throw BusinessErrorException.Invalid("certificate_without_material", "证书至少需要一对证书与私钥。");
                }
            }
            else
            {
                if (request.Pairs.Count > 4)
                {
                    throw BusinessErrorException.Invalid("too_many_certificate_pairs", "最多支持 4 对证书与私钥。");
                }

                pairs = request.Pairs.Select(ValidateMaterial).ToList();
            }
        }
        else
        {
            if (request.AcmeIssuerId is null || domains.Count == 0)
            {
                throw BusinessErrorException.Invalid(
                    "invalid_acme_certificate",
                    "ACME 证书必须选择签发配置并填写至少一个域名。");
            }

            if (request.Pairs is { Count: > 0 })
            {
                throw BusinessErrorException.Invalid(
                    "acme_certificate_material",
                    "ACME 证书的材料由系统写入，不能手工上传。");
            }
        }

        return new CertificateValues(
            name,
            source,
            domains,
            request.AcmeIssuerId,
            request.AutoRenew,
            pairs);
    }

    public static CertificateMaterialPair ValidateMaterial(CertificatePairRequest pair)
    {
        if (string.IsNullOrWhiteSpace(pair.Cert)
            || !pair.Cert.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("invalid_certificate", "证书必须是 PEM 格式。");
        }

        if (string.IsNullOrWhiteSpace(pair.Key)
            || !pair.Key.Contains("PRIVATE KEY", StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("invalid_private_key", "私钥必须是 PEM 格式。");
        }

        X509Certificate2 certificate;

        try
        {
            certificate = X509Certificate2.CreateFromPem(pair.Cert, pair.Key);
        }
        catch (CryptographicException)
        {
            throw BusinessErrorException.Invalid("certificate_key_mismatch", "证书与私钥无法配对。");
        }

        using (certificate)
        {
            if (!HasMatchingKey(certificate))
            {
                throw BusinessErrorException.Invalid("certificate_key_mismatch", "证书与私钥不匹配。");
            }

            return new CertificateMaterialPair(
                pair.Cert,
                pair.Key,
                certificate.NotBefore.ToUniversalTime(),
                certificate.NotAfter.ToUniversalTime(),
                CertificateSecretProtector.Fingerprint(pair.Key));
        }
    }

    private static bool HasMatchingKey(X509Certificate2 certificate)
    {
        using var rsaPublic = certificate.GetRSAPublicKey();
        using var rsaPrivate = certificate.GetRSAPrivateKey();

        if (rsaPublic is not null && rsaPrivate is not null)
        {
            var left = rsaPublic.ExportParameters(false);
            var right = rsaPrivate.ExportParameters(false);
            return left.Modulus is not null
                   && right.Modulus is not null
                   && left.Modulus.SequenceEqual(right.Modulus)
                   && left.Exponent.SequenceEqual(right.Exponent);
        }

        using var ecdsaPublic = certificate.GetECDsaPublicKey();
        using var ecdsaPrivate = certificate.GetECDsaPrivateKey();

        if (ecdsaPublic is not null && ecdsaPrivate is not null)
        {
            return ecdsaPublic.ExportSubjectPublicKeyInfo()
                .SequenceEqual(ecdsaPrivate.ExportSubjectPublicKeyInfo());
        }

        return false;
    }
}

public sealed record CertificateValues(
    string Name,
    string Source,
    List<string> AcmeDomains,
    Guid? AcmeIssuerId,
    bool AutoRenew,
    IReadOnlyList<CertificateMaterialPair>? Pairs);

/// <summary>校验通过的一对材料；Key 为明文，落库前必须加密。</summary>
public sealed record CertificateMaterialPair(
    string Cert,
    string Key,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    string KeyFingerprint);
