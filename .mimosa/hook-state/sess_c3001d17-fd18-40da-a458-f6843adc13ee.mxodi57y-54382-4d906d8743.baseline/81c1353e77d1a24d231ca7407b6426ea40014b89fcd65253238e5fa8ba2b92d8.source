using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>从冻结快照恢复期望资源与历史密钥；发布执行器与收尾共用。</summary>
public sealed class ReleaseSnapshotLoader(
    CardoDbContext db,
    GatewaySecretProtector protector,
    ILogger<ReleaseSnapshotLoader> logger)
{
    public async Task<List<DesiredResource>?> LoadDesiredAsync(
        ConfigSnapshot snapshot,
        string scope,
        CancellationToken cancellationToken)
    {
        var resources = await db.SnapshotResources
            .Where(x => x.SnapshotId == snapshot.Id)
            .ToListAsync(cancellationToken);

        var secrets = await db.SnapshotSecrets
            .Where(x => x.SnapshotId == snapshot.Id)
            .ToListAsync(cancellationToken);

        var secretsByResource = new Dictionary<string, List<CompiledSecret>>(StringComparer.Ordinal);

        foreach (var secret in secrets)
        {
            string value;

            try
            {
                value = protector.UnprotectPluginSecret(secret.Ciphertext);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return null;
            }

            var key = $"{secret.Kind}:{secret.ResourceId}";

            if (!secretsByResource.TryGetValue(key, out var list))
            {
                list = [];
                secretsByResource[key] = list;
            }

            list.Add(new CompiledSecret(secret.Kind, secret.ResourceId, secret.FieldPath, value));
        }

        var result = new List<DesiredResource>();

        foreach (var resource in resources
                     .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                     .ThenBy(x => x.ResourceId, StringComparer.Ordinal))
        {
            if (scope == ReleaseScopes.Certificates && resource.Kind != SnapshotResourceKinds.Ssl)
            {
                continue;
            }

            if (scope == ReleaseScopes.Credentials && resource.Kind != SnapshotResourceKinds.Credential)
            {
                continue;
            }

            try
            {
                var body = JsonNode.Parse(resource.Body);

                if (body is null)
                {
                    return null;
                }

                result.Add(new DesiredResource(
                    resource.Kind,
                    resource.ResourceId,
                    body,
                    resource.Hash,
                    secretsByResource.GetValueOrDefault(
                        $"{resource.Kind}:{resource.ResourceId}") ?? []));
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<CompiledSecret>>> LoadPriorSecretsAsync(
        Guid? appliedReleaseId,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyList<CompiledSecret>>(StringComparer.Ordinal);

        if (appliedReleaseId is not { } releaseId)
        {
            return result;
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == releaseId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshotId is null)
        {
            return result;
        }

        var rows = await db.SnapshotSecrets
            .Where(x => x.SnapshotId == snapshotId)
            .ToListAsync(cancellationToken);

        foreach (var group in rows.GroupBy(x => $"{x.Kind}:{x.ResourceId}"))
        {
            var list = new List<CompiledSecret>();

            foreach (var row in group)
            {
                try
                {
                    list.Add(new CompiledSecret(
                        row.Kind,
                        row.ResourceId,
                        row.FieldPath,
                        protector.UnprotectPluginSecret(row.Ciphertext)));
                }
                catch (System.Security.Cryptography.CryptographicException)
                {
                    logger.LogWarning(
                        "历史快照 {SnapshotId} 的密钥无法解密，补偿可能不完整。",
                        snapshotId);
                }
            }

            result[group.Key] = list;
        }

        return result;
    }
}
