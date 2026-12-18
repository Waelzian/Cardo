using Cardo.Certificates.Security;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;

namespace Cardo.Certificates.Services;

/// <summary>ACME 账户密钥与上下文的创建；账户密钥缺失时按场景决定新建或失败。</summary>
public sealed class AcmeContextFactory(CertificateSecretProtector protector, IClock clock)
{
    public AcmeSession Create(CertificateIssuer issuer)
    {
        IKey accountKey;
        var created = false;

        if (string.IsNullOrWhiteSpace(issuer.AccountKeyCiphertext))
        {
            accountKey = KeyFactory.NewKey(KeyAlgorithm.ES256);
            issuer.AccountKeyCiphertext = protector.ProtectIssuerSecret(accountKey.ToPem());
            issuer.UpdatedAt = clock.UtcNow;
            created = true;
        }
        else
        {
            accountKey = KeyFactory.FromPem(
                protector.UnprotectIssuerSecret(issuer.AccountKeyCiphertext));
        }

        return new AcmeSession(BuildContext(issuer, accountKey), accountKey, created);
    }

    public AcmeSession Load(CertificateIssuer issuer)
    {
        if (string.IsNullOrWhiteSpace(issuer.AccountKeyCiphertext))
        {
            throw BusinessErrorException.Conflict(
                "acme_account_missing",
                "ACME 账户密钥缺失，无法恢复订单；将重新下单。");
        }

        var accountKey = KeyFactory.FromPem(
            protector.UnprotectIssuerSecret(issuer.AccountKeyCiphertext));

        return new AcmeSession(BuildContext(issuer, accountKey), accountKey, false);
    }

    public static Uri DirectoryUri(string directory)
    {
        var value = directory.Trim();

        if (value.Equals(AcmeDirectories.LetsEncryptProduction, StringComparison.OrdinalIgnoreCase))
        {
            return WellKnownServers.LetsEncryptV2;
        }

        if (value.Equals(AcmeDirectories.LetsEncryptStaging, StringComparison.OrdinalIgnoreCase))
        {
            return WellKnownServers.LetsEncryptStagingV2;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out var custom)
            && (custom.Scheme == Uri.UriSchemeHttps || custom.Scheme == Uri.UriSchemeHttp))
        {
            return custom;
        }

        throw BusinessErrorException.Conflict(
            "invalid_acme_directory",
            $"ACME 目录 {value} 不是合法的 http/https 地址。");
    }

    private static AcmeContext BuildContext(CertificateIssuer issuer, IKey accountKey)
    {
        var directoryUri = DirectoryUri(issuer.AcmeDirectory);
        var handler = new HttpClientHandler();

        // Pebble 使用自签证书；只对回环目录放宽证书校验，生产 CA 保持严格校验。
        if (directoryUri.IsLoopback)
        {
            handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
        }

        return new AcmeContext(
            directoryUri,
            accountKey,
            new AcmeHttpClient(directoryUri, new HttpClient(handler)));
    }
}

public sealed record AcmeSession(AcmeContext Context, IKey AccountKey, bool AccountKeyCreated);
