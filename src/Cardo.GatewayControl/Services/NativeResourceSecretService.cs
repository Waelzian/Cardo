using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 原生资源密钥：按插件 encrypt_fields 自动识别，加上用户显式标注的路径；
/// 明文加密进 native_resource_secrets，body 只保留通用占位符。
/// 更新时回传占位符或留空表示保持原密钥。
/// </summary>
public sealed class NativeResourceSecretService(
    CardoDbContext db,
    GatewaySecretProtector protector,
    PluginPolicyService pluginPolicies,
    Cardo.Shared.Abstractions.IClock clock)
{
    public async Task PrepareAsync(
        GatewayNativeResource resource,
        JsonObject body,
        IReadOnlyList<string>? manualPaths,
        CancellationToken cancellationToken)
    {
        var policy = await pluginPolicies.GetAsync(resource.DeploymentId, cancellationToken);
        var paths = CollectPaths(body, manualPaths, policy);
        var existing = resource.Secrets.ToList();
        var keep = new HashSet<string>(StringComparer.Ordinal);

        foreach (var path in paths)
        {
            var value = SecretPaths.Read(body, path);
            var row = existing.FirstOrDefault(x => x.FieldPath == path);

            if (string.IsNullOrWhiteSpace(value) || SecretMarker.IsAnyMarker(value))
            {
                if (row is not null)
                {
                    // 占位符或留空：保持原密文，body 统一回写占位符。
                    SecretPaths.Set(body, path, SecretMarker.Generic);
                    keep.Add(path);
                }
                else if (value is not null && SecretMarker.IsMarker(value))
                {
                    throw Shared.Abstractions.BusinessErrorException.InvalidField(
                        "native_secret_invalid",
                        path,
                        "密钥占位符没有对应的密文，请重新填写该字段。");
                }

                continue;
            }

            var ciphertext = protector.ProtectPluginSecret(value);

            if (row is null)
            {
                resource.Secrets.Add(new GatewayNativeResourceSecret
                {
                    Id = Guid.CreateVersion7(),
                    NativeResourceId = resource.Id,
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

            SecretPaths.Set(body, path, SecretMarker.Generic);
            keep.Add(path);
        }

        db.GatewayNativeResourceSecrets.RemoveRange(
            existing.Where(x => !keep.Contains(x.FieldPath)));
    }

    public static IReadOnlyList<string> SecretPathsOf(GatewayNativeResource resource)
        => resource.Secrets
            .Select(x => x.FieldPath)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

    private static IReadOnlyList<string> CollectPaths(
        JsonObject body,
        IReadOnlyList<string>? manualPaths,
        PluginPolicySnapshot policy)
    {
        var paths = new List<string>();

        if (body["plugins"] is JsonObject plugins)
        {
            foreach (var pair in plugins)
            {
                if (pair.Value is not JsonObject)
                {
                    continue;
                }

                var schema = policy.HttpSchemas.GetValueOrDefault(pair.Key);

                foreach (var field in PluginSupport.EncryptFields(
                             pair.Key,
                             schema,
                             policy.EncryptFieldsFor(pair.Key)))
                {
                    paths.Add($"plugins.{pair.Key}.{field}");
                }
            }
        }

        foreach (var path in manualPaths ?? [])
        {
            var trimmed = path?.Trim() ?? string.Empty;

            if (trimmed.Length == 0)
            {
                continue;
            }

            if (!IsValidPath(trimmed))
            {
                throw Shared.Abstractions.BusinessErrorException.InvalidField(
                    "native_secret_invalid",
                    trimmed,
                    "密钥路径格式不正确。");
            }

            paths.Add(trimmed);
        }

        return paths
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static bool IsValidPath(string path)
    {
        try
        {
            // 用空对象探测语法；非法路径会抛 InvalidOperationException。
            SecretPaths.Read(new JsonObject(), path);
            return !path.StartsWith('.') && !path.EndsWith('.');
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
