using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed record ApplyOutcome(
    bool Success,
    string? Error,
    int NextSequence,
    IReadOnlyList<ReleaseStep> Executed,
    bool Cancelled = false,
    bool LeaseLost = false,
    bool Inconsistent = false);

/// <summary>
/// 资源级 apply：按快照顺序 upsert（ssl → upstream → consumer_group → consumer → credential
/// → route/stream_route → global_rule），再按逆序删除多余资源。每步写 release_steps；
/// PUT 使用合并密钥后的运行时 body，步骤只保存脱敏体与密文。
/// 写结果未知时先读回判定；更新前用 modifiedIndex 阻止覆盖外部修改。
/// </summary>
public sealed class ReleaseApplier(
    CardoDbContext db,
    IGatewayDataPlane apisix,
    GatewaySecretProtector protector,
    SecretScrubber scrubber,
    IClock clock)
{
    public async Task<ApplyOutcome> ApplyAsync(
        GatewayRelease release,
        IReadOnlyList<DesiredResource> desired,
        IReadOnlyDictionary<string, ObservedState> observed,
        IReadOnlyDictionary<string, IReadOnlyList<CompiledSecret>> priorSecrets,
        ApisixConnection connection,
        PluginSchemaSet schemas,
        ReleaseControl control,
        int sequenceStart,
        CancellationToken cancellationToken)
    {
        var operations = BuildOperations(desired, observed, priorSecrets);
        var sequence = sequenceStart;
        var executed = new List<ReleaseStep>();

        foreach (var operation in operations)
        {
            if (control.LeaseLost)
            {
                return new ApplyOutcome(
                    false,
                    "部署租约已被其他任务接管，发布中止。",
                    sequence,
                    executed,
                    LeaseLost: true);
            }

            if (control.CancelRequested)
            {
                return new ApplyOutcome(false, "发布已按请求取消。", sequence, executed, Cancelled: true);
            }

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

            if (operation.Action == ReleaseStepActions.Update)
            {
                var guard = await ResourceWriteGuard.CheckAsync(
                    apisix,
                    connection,
                    ApiKind(operation.Resource.Kind),
                    operation.Resource.ResourceId,
                    operation.ExpectedModifiedIndex,
                    cancellationToken);

                if (guard is not null)
                {
                    step.Error = guard;
                    step.CompletedAt = clock.UtcNow;
                    await db.SaveChangesAsync(cancellationToken);
                    return new ApplyOutcome(
                        false,
                        $"{operation.Resource.Kind} {operation.Resource.ResourceId}：{guard}",
                        sequence,
                        executed);
                }
            }

            try
            {
                var result = operation.Action == ReleaseStepActions.Delete
                    ? await apisix.DeleteResourceAsync(
                        connection,
                        ApiKind(operation.Resource.Kind),
                        operation.Resource.ResourceId,
                        cancellationToken)
                    : await apisix.PutResourceAsync(
                        connection,
                        ApiKind(operation.Resource.Kind),
                        operation.Resource.ResourceId,
                        operation.RuntimeBody!,
                        cancellationToken);

                step.HttpStatus = result.StatusCode;
                step.Error = scrubber.ScrubAndTruncate(result.Error, operation.AfterSecrets);

                if (!result.Ok)
                {
                    if (result.Outcome == ApisixWriteOutcome.Unknown)
                    {
                        var confirmation = await ConfirmAsync(
                            operation,
                            connection,
                            schemas,
                            cancellationToken);

                        if (confirmation == WriteConfirmation.Applied)
                        {
                            step.Error = ReleaseStepNotes.ConfirmedAfterUnknown;
                            step.CompletedAt = clock.UtcNow;
                            await db.SaveChangesAsync(cancellationToken);
                            executed.Add(step);
                            continue;
                        }

                        step.CompletedAt = clock.UtcNow;
                        await db.SaveChangesAsync(cancellationToken);

                        return confirmation == WriteConfirmation.NotApplied
                            ? new ApplyOutcome(
                                false,
                                $"{operation.Resource.Kind} {operation.Resource.ResourceId} 写入失败：{step.Error}",
                                sequence,
                                executed)
                            : new ApplyOutcome(
                                false,
                                $"{operation.Resource.Kind} {operation.Resource.ResourceId} 结果未知且读回不一致，已保留现场。",
                                sequence,
                                executed,
                                Inconsistent: true);
                    }

                    step.CompletedAt = clock.UtcNow;
                    await db.SaveChangesAsync(cancellationToken);
                    return new ApplyOutcome(
                        false,
                        $"{operation.Resource.Kind} {operation.Resource.ResourceId} apply 失败：{step.Error}",
                        sequence,
                        executed);
                }
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException or InvalidOperationException)
            {
                step.Error = scrubber.ScrubAndTruncate(ex.Message, operation.AfterSecrets);
                step.CompletedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                return new ApplyOutcome(
                    false,
                    $"{operation.Resource.Kind} {operation.Resource.ResourceId} apply 异常：{step.Error}",
                    sequence,
                    executed);
            }

            step.CompletedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            executed.Add(step);
        }

        return new ApplyOutcome(true, null, sequence, executed);
    }

    /// <summary>
    /// 按 scope 持久化观测：全量替换；仅证书/仅凭据只替换对应 kind，其他资源保留。
    /// </summary>
    public async Task PersistObservedAsync(
        Guid deploymentId,
        string scope,
        IReadOnlyList<DesiredResource> desired,
        IReadOnlyDictionary<string, JsonNode> liveBodies,
        IReadOnlyDictionary<string, long?> liveIndexes,
        CancellationToken cancellationToken)
    {
        var existing = await db.ObservedResources
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var kinds = scope switch
        {
            ReleaseScopes.Certificates => new[] { SnapshotResourceKinds.Ssl },
            ReleaseScopes.Credentials => new[] { SnapshotResourceKinds.Credential },
            _ => null,
        };

        var replaced = existing
            .Where(x => kinds is null || kinds.Contains(x.Kind, StringComparer.Ordinal))
            .ToList();

        db.ObservedResources.RemoveRange(replaced);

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
                ModifiedIndex = liveIndexes.GetValueOrDefault(key),
                ObservedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<WriteConfirmation> ConfirmAsync(
        Operation operation,
        ApisixConnection connection,
        PluginSchemaSet schemas,
        CancellationToken cancellationToken)
    {
        try
        {
            var live = await apisix.GetResourceAsync(
                connection,
                ApiKind(operation.Resource.Kind),
                operation.Resource.ResourceId,
                cancellationToken);

            if (operation.Action == ReleaseStepActions.Delete)
            {
                return live.StatusCode == 404
                    ? WriteConfirmation.Applied
                    : WriteConfirmation.NotApplied;
            }

            if (live.StatusCode == 404)
            {
                // 新建未落地；更新时目标已被删除，按未生效处理，交给补偿与后续对账。
                return WriteConfirmation.NotApplied;
            }

            if (!live.Ok || live.Value is null)
            {
                return WriteConfirmation.Unknown;
            }

            var sanitized = ObservedSanitizer.Sanitize(
                operation.Resource.Kind,
                live.Value,
                schemas.Select(operation.Resource.Kind == SnapshotResourceKinds.StreamRoute),
                operation.AfterSecrets.Select(x => x.FieldPath).ToList());

            if (operation.After is not null && ApisixVerification.MatchesManaged(operation.After, sanitized))
            {
                return WriteConfirmation.Applied;
            }

            return operation.Before is not null && ApisixVerification.MatchesManaged(operation.Before, sanitized)
                ? WriteConfirmation.NotApplied
                : WriteConfirmation.Unknown;
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            return WriteConfirmation.Unknown;
        }
    }

    private enum WriteConfirmation
    {
        Applied,
        NotApplied,
        Unknown,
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

    private string? SealSecrets(IReadOnlyList<CompiledSecret>? secrets)
    {
        if (secrets is null || secrets.Count == 0)
        {
            return null;
        }

        var map = secrets.ToDictionary(x => x.FieldPath, x => x.Value, StringComparer.Ordinal);
        return protector.ProtectPluginSecret(JsonSerializer.Serialize(map));
    }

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
