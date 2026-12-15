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
        IReadOnlyList<string>? clearPaths,
        CancellationToken cancellationToken,
        PluginPolicySnapshot? policy = null,
        string? position = null)
    {
        var existing = await db.GatewayPluginSecrets
            .Where(x => x.DeploymentId == deploymentId
                        && x.OwnerKind == ownerKind
                        && x.OwnerId == ownerId)
            .ToListAsync(cancellationToken);

        var keep = new HashSet<string>(StringComparer.Ordinal);
        var clearedPaths = new HashSet<string>(StringComparer.Ordinal);

        // 显式清除：从配置移除字段并删除密文；必填密钥不允许清除。
        foreach (var clearPath in (clearPaths ?? [])
                     .Select(x => x?.Trim() ?? string.Empty)
                     .Where(x => x.Length > 0)
                     .Distinct(StringComparer.Ordinal))
        {
            var separator = clearPath.IndexOf('.');
            if (separator <= 0 || separator == clearPath.Length - 1)
            {
                continue;
            }

            var pluginName = clearPath[..separator];
            var field = clearPath[(separator + 1)..];

            if (IsRequiredSecret(pluginName, field, schemas))
            {
                throw BusinessErrorException.InvalidField(
                    "required_secret",
                    clearPath,
                    "该密钥为必填字段，不能清除；如需更换请输入新值。");
            }

            clearedPaths.Add(clearPath);

            if (plugins[pluginName] is JsonObject instance)
            {
                SecretPaths.TryRemove(instance, field);
            }
        }

        foreach (var pair in plugins.ToList())
        {
            if (pair.Value is not JsonObject instance)
            {
                continue;
            }

            var fields = PluginSupport.EncryptFields(
                pair.Key,
                schemas.GetValueOrDefault(pair.Key),
                policy?.EncryptFieldsFor(pair.Key, position),
                instance);

            foreach (var field in fields)
            {
                var path = $"{pair.Key}.{field}";
                var value = SecretPaths.Read(instance, field);
                var row = existing.FirstOrDefault(x => x.FieldPath == path);

                if (string.IsNullOrWhiteSpace(value) || SecretMarker.IsMarker(value))
                {
                    if (clearedPaths.Contains(path))
                    {
                        // 显式清除优先于“留空保持原值”。
                        SecretPaths.TryRemove(instance, field);
                        continue;
                    }

                    if (row is not null)
                    {
                        // 留空或回传占位符：保持原密钥。
                        SecretPaths.Set(instance, field, SecretMarker.For(
                            protector.UnprotectPluginSecret(row.Ciphertext)));
                        keep.Add(path);
                    }
                    else
                    {
                        SecretPaths.TryRemove(instance, field);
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

    private static bool IsRequiredSecret(
        string pluginName,
        string field,
        IReadOnlyDictionary<string, JsonObject> schemas)
    {
        var definition = PluginCatalog.Find(pluginName);

        if (definition is not null)
        {
            return definition.Fields.Any(x => x.Name == field && x.Required);
        }

        if (schemas.TryGetValue(pluginName, out var schema)
            && schema["required"] is JsonArray required)
        {
            return required.Any(x => x?.GetValue<string>() == field);
        }

        return false;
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
        CancellationToken cancellationToken,
        PluginPolicySnapshot? policy = null,
        string? position = null)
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

            foreach (var field in PluginSupport.EncryptFields(
                         pair.Key,
                         schemas.GetValueOrDefault(pair.Key),
                         policy?.EncryptFieldsFor(pair.Key, position)))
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
