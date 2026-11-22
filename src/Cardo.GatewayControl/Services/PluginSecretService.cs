using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 草稿插件密钥：保存时把 encrypt_fields 明文加密到 gateway.plugin_secrets，
/// 插件 JSON 只保留指纹占位符；更新时留空或提交占位符表示保持原值。
/// </summary>
public sealed class PluginSecretService(
    CardoDbContext db,
    GatewaySecretProtector protector,
    IClock clock)
{
    public async Task PrepareAsync(
        Guid deploymentId,
        string ownerKind,
        string ownerId,
        JsonObject plugins,
        IReadOnlyDictionary<string, JsonObject> schemas,
        CancellationToken cancellationToken)
    {
        var existing = await db.GatewayPluginSecrets
            .Where(x => x.DeploymentId == deploymentId
                        && x.OwnerKind == ownerKind
                        && x.OwnerId == ownerId)
            .ToListAsync(cancellationToken);

        var keep = new HashSet<string>(StringComparer.Ordinal);

        foreach (var pair in plugins.ToList())
        {
            if (pair.Value is not JsonObject instance)
            {
                continue;
            }

            var fields = PluginSupport.EncryptFields(pair.Key, schemas.GetValueOrDefault(pair.Key));

            foreach (var field in fields)
            {
                var path = $"{pair.Key}.{field}";
                var value = SecretPaths.Read(instance, field);
                var row = existing.FirstOrDefault(x => x.FieldPath == path);

                if (string.IsNullOrWhiteSpace(value) || SecretMarker.IsMarker(value))
                {
                    if (row is not null)
                    {
                        // 留空或回传占位符：保持原密钥。
                        SecretPaths.Set(instance, field, SecretMarker.For(
                            protector.UnprotectPluginSecret(row.Ciphertext)));
                        keep.Add(path);
                    }
                    else
                    {
                        SecretPaths.Remove(instance, field);
                    }

                    continue;
                }

                var ciphertext = protector.ProtectPluginSecret(value);

                if (row is null)
                {
                    db.GatewayPluginSecrets.Add(new GatewayPluginSecret
                    {
                        Id = Guid.CreateVersion7(),
                        DeploymentId = deploymentId,
                        OwnerKind = ownerKind,
                        OwnerId = ownerId,
                        FieldPath = path,
                        Ciphertext = ciphertext,
                        UpdatedAt = clock.UtcNow,
                    });
                }
                else
                {
                    row.Ciphertext = ciphertext;
                    row.UpdatedAt = clock.UtcNow;
                }

                SecretPaths.Set(instance, field, SecretMarker.For(value));
                keep.Add(path);
            }
        }

        db.GatewayPluginSecrets.RemoveRange(
            existing.Where(x => !keep.Contains(x.FieldPath)));
    }

    /// <summary>克隆或复制草稿时，把密钥重新加密到目标部署的新所有者。</summary>
    public async Task CopyAsync(
        Guid sourceDeploymentId,
        Guid targetDeploymentId,
        string ownerKind,
        string sourceOwnerId,
        string targetOwnerId,
        JsonObject plugins,
        IReadOnlyDictionary<string, JsonObject> schemas,
        CancellationToken cancellationToken)
    {
        var source = await db.GatewayPluginSecrets
            .Where(x => x.DeploymentId == sourceDeploymentId
                        && x.OwnerKind == ownerKind
                        && x.OwnerId == sourceOwnerId)
            .ToListAsync(cancellationToken);

        foreach (var pair in plugins)
        {
            if (pair.Value is not JsonObject instance)
            {
                continue;
            }

            foreach (var field in PluginSupport.EncryptFields(pair.Key, schemas.GetValueOrDefault(pair.Key)))
            {
                var path = $"{pair.Key}.{field}";
                var row = source.FirstOrDefault(x => x.FieldPath == path);

                if (row is null)
                {
                    continue;
                }

                db.GatewayPluginSecrets.Add(new GatewayPluginSecret
                {
                    Id = Guid.CreateVersion7(),
                    DeploymentId = targetDeploymentId,
                    OwnerKind = ownerKind,
                    OwnerId = targetOwnerId,
                    FieldPath = path,
                    Ciphertext = protector.ProtectPluginSecret(
                        protector.UnprotectPluginSecret(row.Ciphertext)),
                    UpdatedAt = clock.UtcNow,
                });
            }
        }
    }
}
