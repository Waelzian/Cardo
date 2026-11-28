using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>证书保存期规则：用途、SNI、证书链与私钥匹配、ACME 字段。</summary>
public static class CertificateRules
{
    private static readonly string[] Protocols = ["TLSv1.1", "TLSv1.2", "TLSv1.3"];

    public static CertificateValues Validate(CertificateUpsertRequest request, bool isCreate)
    {
        var name = GatewayValidation.RequiredText(request.Name, 100, "证书名称");
        var usage = request.Usage?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!CertificateUsages.IsValid(usage))
        {
            throw BusinessErrorException.Invalid("invalid_certificate_usage", "证书用途只能是 server 或 client。");
        }

        var source = string.IsNullOrWhiteSpace(request.Source)
            ? CertificateSources.Manual
            : request.Source.Trim().ToLowerInvariant();

        if (!CertificateSources.IsValid(source))
        {
            throw BusinessErrorException.Invalid("invalid_certificate_source", "证书来源只能是 manual 或 acme。");
        }

        var snis = (request.Snis ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (snis.Any(x => !GatewayValidation.IsCertificateHostname(x)))
        {
            throw BusinessErrorException.Invalid("invalid_sni", "证书 SNI 必须是合法主机名（可带 *. 通配）。");
        }

        var protocols = (request.SslProtocols ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (protocols.Any(x => !Protocols.Contains(x, StringComparer.Ordinal)))
        {
            throw BusinessErrorException.Invalid("invalid_ssl_protocol", "SSL 协议只能是 TLSv1.1、TLSv1.2 或 TLSv1.3。");
        }

        var clientCa = string.IsNullOrWhiteSpace(request.ClientCa) ? null : request.ClientCa.Trim();
        var clientDepth = request.ClientDepth ?? 1;

        if (clientDepth is < 0 or > 16)
        {
            throw BusinessErrorException.Invalid("invalid_client_depth", "客户端证书链深度需在 0 到 16 之间。");
        }

        if (clientCa is not null && !clientCa.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("invalid_client_ca", "客户端 CA 必须是 PEM 证书。");
        }

        var domains = (request.AcmeDomains ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (domains.Any(x => !GatewayValidation.IsCertificateHostname(x)))
        {
            throw BusinessErrorException.Invalid("invalid_acme_domain", "ACME 域名必须是合法主机名（可带 *. 通配）。");
        }

        var pairs = new List<CertificateMaterial>();

        if (source == CertificateSources.Manual)
        {
            if (usage == CertificateUsages.Server && snis.Count == 0)
            {
                throw BusinessErrorException.Invalid("certificate_without_sni", "server 证书至少需要一个 SNI。");
            }

            if (usage == CertificateUsages.Client && snis.Count > 0)
            {
                throw BusinessErrorException.Invalid("client_certificate_sni", "client 证书不绑定 SNI。");
            }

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

                foreach (var pair in request.Pairs)
                {
                    ValidateMaterial(pair);
                }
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

            if (usage == CertificateUsages.Client)
            {
                throw BusinessErrorException.Invalid("acme_client_certificate", "ACME 只支持 server 证书。");
            }
        }

        return new CertificateValues(
            name,
            usage,
            source,
            snis,
            protocols,
            clientCa,
            clientDepth,
            domains,
            request.AcmeIssuerId,
            request.AutoRenew,
            request.Pairs,
            request.Pairs is null);
    }

    public static (DateTimeOffset NotBefore, DateTimeOffset NotAfter, string Fingerprint, string Hash)
        ValidateMaterial(CertificatePairRequest pair)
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

            return (
                certificate.NotBefore.ToUniversalTime(),
                certificate.NotAfter.ToUniversalTime(),
                GatewaySecretProtector.Fingerprint(pair.Key),
                GatewaySecretProtector.Hash(pair.Key));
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
    string Usage,
    string Source,
    List<string> Snis,
    List<string> SslProtocols,
    string? ClientCa,
    int ClientDepth,
    List<string> AcmeDomains,
    Guid? AcmeIssuerId,
    bool AutoRenew,
    IReadOnlyList<CertificatePairRequest>? Pairs,
    bool KeepExistingPairs);
