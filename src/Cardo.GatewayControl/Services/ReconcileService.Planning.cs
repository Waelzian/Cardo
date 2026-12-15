using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReconcileService
{
    private static List<DesiredResource>? ParseDesired(
        ConfigSnapshot snapshot,
        IReadOnlyDictionary<string, IReadOnlyList<CompiledSecret>> secrets)
    {
        var result = new List<DesiredResource>();

        foreach (var resource in snapshot.Resources
                     .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                     .ThenBy(x => x.ResourceId, StringComparer.Ordinal))
        {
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
                    secrets.GetValueOrDefault(
                        $"{resource.Kind}:{resource.ResourceId}") ?? []));
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return result;
    }

    private static List<Operation> BuildOperations(
        IReadOnlyList<DesiredResource> desired,
        IReadOnlyDictionary<string, ObservedState> observed,
        IReadOnlyDictionary<string, IReadOnlyList<CompiledSecret>> priorSecrets)
    {
        var operations = new List<Operation>();

        foreach (var resource in desired
                     .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
                     .ThenBy(x => x.ResourceId, StringComparer.Ordinal))
        {
            // 快照 body 保存占位符；下发给数据面的必须是解析后的 RuntimeBody。
            var body = resource.RuntimeBody();

            if (SecretPaths.ContainsMarker(body))
            {
                throw new InvalidOperationException(
                    $"资源 {resource.Kind}/{resource.ResourceId} 含未解析的密钥占位符，拒绝下发。");
            }

            var key = ApisixObservedReader.Key(resource.Kind, resource.ResourceId);

            if (!observed.TryGetValue(key, out var current))
            {
                operations.Add(new Operation(
                    ReleaseStepActions.Create,
                    resource.Kind,
                    resource.ResourceId,
                    null,
                    body,
                    null,
                    resource.Secrets,
                    [],
                    null));
                continue;
            }

            if (resource.Secrets.Count > 0
                || !ApisixVerification.MatchesManaged(body, current.Body))
            {
                operations.Add(new Operation(
                    ReleaseStepActions.Update,
                    resource.Kind,
                    resource.ResourceId,
                    ApisixObservedReader.SanitizeBefore(current.Body),
                    body,
                    null,
                    resource.Secrets,
                    priorSecrets.GetValueOrDefault(key) ?? [],
                    current.ModifiedIndex));
            }
        }

        foreach (var current in observed.Values
                     .Where(x => desired.All(d => d.Kind != x.Kind || d.ResourceId != x.ResourceId))
                     .OrderByDescending(x => SnapshotResourceKinds.Order(x.Kind))
                     .ThenByDescending(x => x.ResourceId, StringComparer.Ordinal))
        {
            var key = ApisixObservedReader.Key(current.Kind, current.ResourceId);
            operations.Add(new Operation(
                ReleaseStepActions.Delete,
                current.Kind,
                current.ResourceId,
                ApisixObservedReader.SanitizeBefore(current.Body),
                null,
                null,
                [],
                priorSecrets.GetValueOrDefault(key) ?? [],
                null));
        }

        return operations;
    }

    private static bool ContainsMarker(JsonNode node)
        => node switch
        {
            JsonObject obj => obj.Any(x => ContainsMarker(x.Value!)),
            JsonArray array => array.Any(x => x is not null && ContainsMarker(x)),
            JsonValue value => value.TryGetValue<string>(out var text) && SecretMarker.IsAnyMarker(text),
            _ => false,
        };

    private JsonObject WithSecrets(JsonNode body, IReadOnlyList<CompiledSecret> secrets)
    {
        var result = (JsonObject)body.DeepClone();

        foreach (var secret in secrets)
        {
            SecretPaths.Set(result, secret.FieldPath, secret.Value);
        }

        return result;
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyList<CompiledSecret>>> LoadSecretsAsync(
        Guid snapshotId,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, IReadOnlyList<CompiledSecret>>(StringComparer.Ordinal);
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
                    return result;
                }
            }

            result[group.Key] = list;
        }

        return result;
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyList<CompiledSecret>>> LoadPriorSecretsAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        if (deployment.AppliedReleaseId is not { } releaseId)
        {
            return new Dictionary<string, IReadOnlyList<CompiledSecret>>(StringComparer.Ordinal);
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == releaseId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        return snapshotId is null
            ? new Dictionary<string, IReadOnlyList<CompiledSecret>>(StringComparer.Ordinal)
            : await LoadSecretsAsync(snapshotId.Value, cancellationToken);
    }
}
