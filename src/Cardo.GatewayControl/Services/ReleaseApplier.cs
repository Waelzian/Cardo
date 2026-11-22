using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed record ApplyOutcome(
    bool Success,
    string? Error,
    int NextSequence,
    IReadOnlyList<ReleaseStep> Executed);

/// <summary>
/// 资源级 apply：按快照顺序 upsert（ssl → upstream → consumer_group → consumer → credential
/// → route/stream_route → global_rule），再按逆序删除多余资源。每步写 release_steps；
/// PUT 使用合并密钥后的运行时 body，步骤只保存脱敏体与密文。
/// </summary>
public sealed class ReleaseApplier(
    CardoDbContext db,
    ApisixAdminClient apisix,
    GatewaySecretProtector protector,
    IClock clock)
{
    public async Task<ApplyOutcome> ApplyAsync(
        GatewayRelease release,
        IReadOnlyList<DesiredResource> desired,
        IReadOnlyDictionary<string, ObservedState> observed,
        IReadOnlyDictionary<string, IReadOnlyList<CompiledSecret>> priorSecrets,
        ApisixConnection connection,
        int sequenceStart,
        CancellationToken cancellationToken)
    {
        var operations = BuildOperations(desired, observed, priorSecrets);
        var sequence = sequenceStart;
        var executed = new List<ReleaseStep>();

        foreach (var operation in operations)
        {
            sequence++;
            var step = new ReleaseStep
            {
                Id = Guid.CreateVersion7(),
                ReleaseId = release.Id,
                Sequence = sequence,
                Phase = ReleaseStepPhases.Apply,
                Action = operation.Action,
                Kind = operation.Resource.Kind,
                ResourceId = operation.Resource.ResourceId,
                Before = operation.Before?.ToJsonString(),
                After = operation.After?.ToJsonString(),
                BeforeHash = operation.Before is null
                    ? null
                    : Compilation.ResourceNormalizer.Hash(operation.Before),
                AfterHash = operation.After is null
                    ? null
                    : Compilation.ResourceNormalizer.Hash(operation.After),
                BeforeSecrets = SealSecrets(operation.BeforeSecrets),
                AfterSecrets = SealSecrets(operation.AfterSecrets),
                StartedAt = clock.UtcNow,
            };

            db.ReleaseSteps.Add(step);

            try
            {
                var result = operation.Action == ReleaseStepActions.Delete
                    ? await apisix.DeleteResourceAsync(
                        connection,
                        ReleaseCompensation.ApiKind(operation.Resource.Kind),
                        operation.Resource.ResourceId,
                        cancellationToken)
                    : await apisix.PutResourceAsync(
                        connection,
                        ReleaseCompensation.ApiKind(operation.Resource.Kind),
                        operation.Resource.ResourceId,
                        operation.RuntimeBody!,
                        cancellationToken);

                step.HttpStatus = result.StatusCode;
                step.Error = Truncate(result.Error);

                if (!result.Ok)
                {
                    step.CompletedAt = clock.UtcNow;
                    await db.SaveChangesAsync(cancellationToken);
                    return new ApplyOutcome(
                        false,
                        $"{operation.Resource.Kind} {operation.Resource.ResourceId} apply 失败：{result.Error}",
                        sequence,
                        executed);
                }
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException or InvalidOperationException)
            {
                step.Error = Truncate(ex.Message);
                step.CompletedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                return new ApplyOutcome(
                    false,
                    $"{operation.Resource.Kind} {operation.Resource.ResourceId} apply 异常：{ex.Message}",
                    sequence,
                    executed);
            }

            step.CompletedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            executed.Add(step);
        }

        return new ApplyOutcome(true, null, sequence, executed);
    }

    public async Task PersistObservedAsync(
        Guid deploymentId,
        IReadOnlyList<DesiredResource> desired,
        IReadOnlyDictionary<string, JsonNode> liveBodies,
        CancellationToken cancellationToken)
    {
        var existing = await db.ObservedResources
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        db.ObservedResources.RemoveRange(existing);

        var now = clock.UtcNow;

        foreach (var resource in desired)
        {
            var key = ApisixObservedReader.Key(resource.Kind, resource.ResourceId);
            var body = liveBodies.GetValueOrDefault(key) ?? resource.Body;

            db.ObservedResources.Add(new ObservedResource
            {
                DeploymentId = deploymentId,
                Kind = resource.Kind,
                ResourceId = resource.ResourceId,
                Body = body.ToJsonString(),
                Hash = Compilation.ResourceNormalizer.Hash(body),
                ObservedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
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
                resource.RuntimeBody());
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
            resource.RuntimeBody());
    }

    private string? SealSecrets(IReadOnlyList<CompiledSecret>? secrets)
    {
        if (secrets is null || secrets.Count == 0)
        {
            return null;
        }

        var map = secrets.ToDictionary(x => x.FieldPath, x => x.Value, StringComparer.Ordinal);
        return protector.ProtectPluginSecret(JsonSerializer.Serialize(map));
    }

    private static string? Truncate(string? value)
        => value is null || value.Length <= 1000 ? value : value[..1000];

    private sealed record Operation(
        string Action,
        DesiredResource Resource,
        JsonNode? Before,
        JsonNode? After,
        IReadOnlyList<CompiledSecret> BeforeSecrets,
        IReadOnlyList<CompiledSecret> AfterSecrets,
        JsonObject? RuntimeBody);
}
