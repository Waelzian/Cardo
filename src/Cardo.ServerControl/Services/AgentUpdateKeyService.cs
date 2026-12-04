using System.Security.Cryptography;
using System.Text;
using Cardo.Data;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>
/// Agent 更新签名密钥。使用 ECDSA P-256（.NET 内置），私钥经 Data Protection 加密后
/// 存储在 platform_settings，公钥随 SessionAck 下发给代理；重启后签名继续有效。
/// </summary>
public sealed class AgentUpdateKeyService(
    CardoDbContext db,
    PlatformSettingsStore settingsStore,
    IDataProtectionProvider protectorProvider)
{
    private const string SettingKey = "agent.update_signing_key";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly IDataProtector protector = protectorProvider.CreateProtector("Cardo.ServerControl.AgentUpdate.v1");

    public async Task<AgentUpdateSigner> GetAsync(CancellationToken cancellationToken)
    {
        var existing = await db.PlatformSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Key == SettingKey, cancellationToken);

        if (existing is not null && !string.IsNullOrWhiteSpace(existing.Value))
        {
            try
            {
                return AgentUpdateSigner.Import(Convert.FromBase64String(protector.Unprotect(existing.Value)));
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
            {
                // 密钥环更换后旧私钥不可用；重新生成并重签全部发行包，避免历史签名全部失效。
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
                    return AgentUpdateSigner.Import(Convert.FromBase64String(protector.Unprotect(existing.Value)));
                }
                catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
                {
                }
            }

            var signer = AgentUpdateSigner.Create();
            await settingsStore.SaveAsync(
                new Dictionary<string, string?>
                {
                    [SettingKey] = protector.Protect(Convert.ToBase64String(signer.ExportPkcs8())),
                },
                null,
                cancellationToken);

            await ResignReleasesAsync(signer, cancellationToken);
            return signer;
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task ResignReleasesAsync(AgentUpdateSigner signer, CancellationToken cancellationToken)
    {
        var releases = await db.AgentReleases.ToListAsync(cancellationToken);
        if (releases.Count == 0)
        {
            return;
        }

        foreach (var release in releases)
        {
            var manifest = AgentReleaseManifest.Build(
                release.Version,
                release.Platform,
                release.Arch,
                release.Sha256,
                release.SizeBytes);
            release.Signature = Convert.ToBase64String(signer.Sign(Encoding.UTF8.GetBytes(manifest)));
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>ECDSA P-256 签名器；签名使用 DER 编码，Go 端用 VerifyASN1 校验。</summary>
public sealed class AgentUpdateSigner : IDisposable
{
    private readonly ECDsa key;

    private AgentUpdateSigner(ECDsa key)
    {
        this.key = key;
        PublicKeyBase64 = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }

    public string PublicKeyBase64 { get; }

    public static AgentUpdateSigner Create()
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new AgentUpdateSigner(key);
    }

    public static AgentUpdateSigner Import(byte[] pkcs8)
    {
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(pkcs8, out _);
        return new AgentUpdateSigner(key);
    }

    public byte[] ExportPkcs8()
        => key.ExportPkcs8PrivateKey();

    public byte[] Sign(byte[] data)
        => key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    public void Dispose() => key.Dispose();
}
