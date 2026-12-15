using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Stores;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReleaseApplier
{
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
            // Body 在快照中以占位符保存，密钥由 RuntimeBody 从 snapshot_secrets 解析。
            if (SecretPaths.ContainsMarker(resource.RuntimeBody()))
            {
                throw new InvalidOperationException(
                    $"资源 {resource.Kind}/{resource.ResourceId} 含未解析的密钥占位符，拒绝下发。");
            }

            var key = ApisixObservedReader.Key(resource.Kind, resource.ResourceId);
            observed.TryGetValue(key, out var current);
            var operation = BuildUpsert(
                resource,
                current,
                priorSecrets.GetValueOrDefault(key) ?? []);

            if (operation is not null)
            {
                operations.Add(operation);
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
                new DesiredResource(current.Kind, current.ResourceId, current.Body, string.Empty, []),
                current.Body.DeepClone(),
                null,
                priorSecrets.GetValueOrDefault(key) ?? [],
                [],
                null,
                null));
        }

        return operations;
    }

    private static Operation? BuildUpsert(
        DesiredResource resource,
        ObservedState? current,
        IReadOnlyList<CompiledSecret> beforeSecrets)
    {
        if (current is null)
        {
            return new Operation(
                ReleaseStepActions.Create,
                resource,
                null,
                resource.Body.DeepClone(),
                [],
                resource.Secrets,
                resource.RuntimeBody(),
                null);
        }

        if (resource.Secrets.Count == 0
            && ApisixVerification.MatchesManaged(resource.Body, current.Body))
        {
            return null;
        }

        return new Operation(
            ReleaseStepActions.Update,
            resource,
            ApisixObservedReader.SanitizeBefore(current.Body),
            resource.Body.DeepClone(),
            beforeSecrets,
            resource.Secrets,
            resource.RuntimeBody(),
            current.ModifiedIndex);
    }

    internal static string ApiKind(string? kind) => ReleaseCompensation.ApiKind(kind);

    private sealed record Operation(
        string Action,
        DesiredResource Resource,
        JsonNode? Before,
        JsonNode? After,
        IReadOnlyList<CompiledSecret> BeforeSecrets,
        IReadOnlyList<CompiledSecret> AfterSecrets,
        JsonObject? RuntimeBody,
        long? ExpectedModifiedIndex);
}
