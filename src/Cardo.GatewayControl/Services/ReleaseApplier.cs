using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed record ApplyOutcome(
    bool Success,
    string? Error,
    int NextSequence,
    IReadOnlyList<ReleaseStep> Executed);

/// <summary>
/// 资源级 apply：新增/更新 upstream → 新增/更新 route → 删除多余 route → 删除多余 upstream。
/// 每步写 release_steps，失败时停止后续步骤并由调用方补偿。
/// </summary>
public sealed class ReleaseApplier(
    CardoDbContext db,
    ApisixAdminClient apisix,
    IClock clock)
{
    public async Task<ApplyOutcome> ApplyAsync(
        GatewayRelease release,
        IReadOnlyList<DesiredResource> desired,
        IReadOnlyDictionary<string, ObservedState> observed,
        ApisixConnection connection,
        int sequenceStart,
        CancellationToken cancellationToken)
    {
        var operations = BuildOperations(desired, observed);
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
                BeforeHash = operation.Before is null ? null : Compilation.ResourceNormalizer.Hash(operation.Before),
                AfterHash = operation.After is null ? null : Compilation.ResourceNormalizer.Hash(operation.After),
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
                        operation.After!,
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
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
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
        IReadOnlyDictionary<string, ObservedState> observed)
    {
        var operations = new List<Operation>();

        foreach (var resource in desired.Where(x => x.Kind == "upstream"))
        {
            AddUpsert(resource, observed, operations);
        }

        foreach (var resource in desired.Where(x => x.Kind == "route"))
        {
            AddUpsert(resource, observed, operations);
        }

        foreach (var current in observed.Values
                     .Where(x => x.Kind == "route"
                                 && desired.All(d => d.Kind != "route" || d.ResourceId != x.ResourceId)))
        {
            operations.Add(DeleteOperation(current));
        }

        foreach (var current in observed.Values
                     .Where(x => x.Kind == "upstream"
                                 && desired.All(d => d.Kind != "upstream" || d.ResourceId != x.ResourceId)))
        {
            operations.Add(DeleteOperation(current));
        }

        return operations;
    }

    private static void AddUpsert(
        DesiredResource resource,
        IReadOnlyDictionary<string, ObservedState> observed,
        List<Operation> operations)
    {
        if (!observed.TryGetValue(ApisixObservedReader.Key(resource.Kind, resource.ResourceId), out var current))
        {
            operations.Add(new Operation(
                ReleaseStepActions.Create,
                resource,
                null,
                resource.Body.DeepClone()));
            return;
        }

        if (ApisixVerification.Matches(resource.Body, current.Body))
        {
            return;
        }

        operations.Add(new Operation(
            ReleaseStepActions.Update,
            resource,
            ApisixObservedReader.SanitizeBefore(current.Body),
            resource.Body.DeepClone()));
    }

    private static Operation DeleteOperation(ObservedState current)
        => new(
            ReleaseStepActions.Delete,
            new DesiredResource(current.Kind, current.ResourceId, current.Body, string.Empty),
            ApisixObservedReader.SanitizeBefore(current.Body),
            null);

    private static string? Truncate(string? value)
        => value is null || value.Length <= 1000 ? value : value[..1000];

    private sealed record Operation(
        string Action,
        DesiredResource Resource,
        JsonNode? Before,
        JsonNode? After);
}
