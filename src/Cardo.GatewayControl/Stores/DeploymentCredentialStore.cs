using System.Security.Cryptography;
using Cardo.Data;
using Cardo.GatewayControl.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Stores;

/// <summary>部署凭据的读取：只在进程内解出明文，供 Admin API 调用；不在响应中返回。</summary>
public sealed class DeploymentCredentialStore(
    CardoDbContext db,
    DeploymentCredentialProtector protector,
    ILogger<DeploymentCredentialStore> logger)
{
    /// <summary>
    /// 解出某部署的两把 key；缺失或解密失败返回 null。解密失败只记录告警，不输出密文。
    /// </summary>
    public async Task<DeploymentKeys?> FindAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var credential = await db.DeploymentCredentials
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        if (credential is null)
        {
            return null;
        }

        try
        {
            return new DeploymentKeys(
                protector.Unprotect(credential.AdminKeyCiphertext),
                protector.Unprotect(credential.ViewerKeyCiphertext),
                credential.AdminKeyFingerprint,
                credential.ViewerKeyFingerprint,
                credential.UpdatedAt);
        }
        catch (CryptographicException ex)
        {
            logger.LogWarning(ex, "部署 {DeploymentId} 的凭据无法解密，请轮换凭据。", deploymentId);
            return null;
        }
    }
}

public sealed record DeploymentKeys(
    string AdminKey,
    string ViewerKey,
    string AdminFingerprint,
    string ViewerFingerprint,
    DateTimeOffset UpdatedAt);
