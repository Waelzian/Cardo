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
public sealed partial class ReleaseApplier(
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
}
