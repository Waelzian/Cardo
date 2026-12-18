using System.Security.Cryptography;
using System.Text;
using Cardo.Data;
using Cardo.Platform;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Apps.Infrastructure;

/// <summary>
/// 应用包签名密钥。使用 ECDSA P-256（与 Agent 自更新一致），私钥经 Data Protection 加密后
/// 存放在 platform_settings；签名覆盖完整规范化 manifest，防止数据库内容被静默篡改。
/// </summary>
public sealed class AppPackageSigningKeyService(
    CardoDbContext db,
    PlatformSettingsStore settingsStore,
    IDataProtectionProvider protectorProvider,
    Microsoft.Extensions.Logging.ILogger<AppPackageSigningKeyService> logger)
{
    private const string SettingKey = "app.package_signing_key";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly IDataProtector protector =
        protectorProvider.CreateProtector("Cardo.Apps.PackageSigning.v1");

    public async Task<AppPackageSigner> GetAsync(CancellationToken cancellationToken)
    {
        var existing = await db.PlatformSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Key == SettingKey, cancellationToken);

        if (existing is not null && !string.IsNullOrWhiteSpace(existing.Value))
        {
            try
            {
                return AppPackageSigner.Import(protector.Unprotect(existing.Value));
            }
            catch (CryptographicException ex)
            {
                logger.LogError(ex, "应用包签名密钥无法解密；拒绝自动覆盖旧密钥以免使已发布版本全部失效。");
                throw new InvalidOperationException(
                    "应用包签名密钥无法解密，请恢复 Data Protection 密钥环或按运维流程重置签名密钥。", ex);
            }
        }

        await Gate.WaitAsync(cancellationToken);
        try
        {
            existing = await db.PlatformSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Key == SettingKey, cancellationToken);

            if (existing is not null && !string.IsNullOrWhiteSpace(existing.Value))
            {
                try
                {
                    return AppPackageSigner.Import(protector.Unprotect(existing.Value));
                }
                catch (CryptographicException ex)
                {
                    logger.LogError(ex, "应用包签名密钥无法解密；拒绝自动覆盖旧密钥。");
                    throw new InvalidOperationException(
                        "应用包签名密钥无法解密，请恢复 Data Protection 密钥环或按运维流程重置签名密钥。", ex);
                }
            }

            var signer = AppPackageSigner.Create();
            await settingsStore.SaveAsync(
                new Dictionary<string, string?>
                {
                    [SettingKey] = protector.Protect(signer.ExportPkcs8Base64()),
                },
                null,
                cancellationToken);
            return signer;
        }
        finally
        {
            Gate.Release();
        }
    }
}

/// <summary>ECDSA P-256 签名器；签名载荷为 <c>cardo-app-package-v1\n{canonicalJson}</c>。</summary>
public sealed class AppPackageSigner : IDisposable
{
    public const string PayloadPrefix = "cardo-app-package-v1";

    private readonly ECDsa key;

    private AppPackageSigner(ECDsa key)
    {
        this.key = key;
        PublicKeyBase64 = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }

    public string PublicKeyBase64 { get; }

    public static AppPackageSigner Create()
        => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

    public static AppPackageSigner Import(string pkcs8Base64)
    {
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(Convert.FromBase64String(pkcs8Base64), out _);
        return new AppPackageSigner(key);
    }

    public string ExportPkcs8Base64()
        => Convert.ToBase64String(key.ExportPkcs8PrivateKey());

    public string Sign(string canonicalJson)
        => Convert.ToBase64String(
            key.SignData(
                Encoding.UTF8.GetBytes(Payload(canonicalJson)),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence));

    public bool Verify(string canonicalJson, string signatureBase64)
    {
        try
        {
            return key.VerifyData(
                Encoding.UTF8.GetBytes(Payload(canonicalJson)),
                Convert.FromBase64String(signatureBase64),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public void Dispose() => key.Dispose();

    private static string Payload(string canonicalJson) => $"{PayloadPrefix}\n{canonicalJson}";
}
