using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReconcileService
{
    public async Task<ReconcileRunResponse> ReconcileAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.Reconcile);

        if (deployment.TargetReleaseId is not { } targetReleaseId)
        {
            throw BusinessErrorException.Conflict("no_target_release", "该部署没有目标发布，无法收敛。");
        }

        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("release_in_progress", "该部署有进行中的发布。");
        }

        var release = await db.GatewayReleases
                          .FirstOrDefaultAsync(
                              x => x.Id == targetReleaseId && x.DeploymentId == deploymentId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("目标发布");

        if (release.SnapshotId is not { } snapshotId)
        {
            throw BusinessErrorException.Conflict("no_snapshot", "目标发布没有可用的配置快照。");
        }

        var snapshot = await db.ConfigSnapshots
            .Include(x => x.Resources)
            .FirstOrDefaultAsync(x => x.Id == snapshotId, cancellationToken)
            ?? throw BusinessErrorException.Conflict("no_snapshot", "目标发布的快照不存在。");

        var owner = $"reconcile:{Guid.CreateVersion7()}";

        if (!await leases.TryAcquireAsync(deploymentId, owner, cancellationToken))
        {
            throw BusinessErrorException.Conflict("deployment_busy", "该部署正在被其他任务占用。");
        }

        var run = new ReconcileRun
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            ReleaseId = release.Id,
            Status = ReconcileRunStatuses.Running,
            StartedAt = clock.UtcNow,
            Steps = "[]",
        };

        db.ReconcileRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        var steps = new List<JsonObject>();
        var applied = new List<AppliedStep>();
        var liveBodies = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        var liveIndexes = new Dictionary<string, long?>(StringComparer.Ordinal);

        using var heartbeatSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var control = new ReleaseControl();
        var heartbeat = HeartbeatAsync(deploymentId, owner, control, heartbeatSource.Token);

        try
        {
            var keys = await credentials.FindAsync(deploymentId, cancellationToken);

            if (keys is null)
            {
                return await FinishAsync(run, ReconcileRunStatuses.Failed, "缺少部署凭据。", steps, actor, cancellationToken);
            }

            var secrets = await LoadSecretsAsync(snapshot.Id, cancellationToken);
            var desired = ParseDesired(snapshot, secrets);

            if (desired is null)
            {
                return await FinishAsync(run, ReconcileRunStatuses.Failed, "快照资源无法解析。", steps, actor, cancellationToken);
            }

            var connection = new ApisixConnection(
                await adminEndpoints.ResolveAsync(deployment, cancellationToken),
                keys.AdminKey,
                keys.ViewerKey);
            var schemas = await pluginPolicies.GetSchemaSetAsync(deploymentId, cancellationToken);
            var priorSecrets = await LoadPriorSecretsAsync(deployment, cancellationToken);
            var remote = await precheck.CheckAsync(
                deployment,
                desired.Select(x => new CompiledResource(
                        x.Kind,
                        x.ResourceId,
                        (JsonObject)x.Body,
                        x.Hash,
                        x.Secrets,
                        []))
                    .ToList(),
                cancellationToken);

            if (!remote.Ok)
            {
                var error = remote.Issues.FirstOrDefault()?.Message ?? "远程预检未通过。";
                return await FinishAsync(run, ReconcileRunStatuses.Failed, error, steps, actor, cancellationToken);
            }

            var observed = await observedReader.ReadAsync(
                connection,
                deploymentId,
                schemas,
                cancellationToken);
            var sequence = 0;

            foreach (var operation in BuildOperations(desired, observed, priorSecrets))
            {
                if (control.LeaseLost)
                {
                    return await FinishAsync(
                        run,
                        ReconcileRunStatuses.Inconsistent,
                        "部署租约已被其他任务接管，收敛中止。",
                        steps,
                        actor,
                        cancellationToken);
                }

                if (control.CancelRequested)
                {
                    return await FinishAsync(
                        run,
                        ReconcileRunStatuses.Failed,
                        "收敛已按请求中止。",
                        steps,
                        actor,
                        cancellationToken);
                }

                sequence++;
                var step = await ExecuteAsync(
                    connection,
                    release,
                    operation,
                    sequence,
                    steps,
                    cancellationToken);

                if (!step.Ok)
                {
                    var compensated = await CompensateAsync(
                        connection,
                        release,
                        applied,
                        sequence,
                        steps,
                        cancellationToken);

                    return await FinishAsync(
                        run,
                        compensated ? ReconcileRunStatuses.Failed : ReconcileRunStatuses.Inconsistent,
                        operation.Error ?? step.Error ?? "apply 失败。",
                        steps,
                        actor,
                        cancellationToken);
                }

                applied.Add(new AppliedStep(
                    operation.Kind,
                    operation.ResourceId,
                    operation.Before,
                    operation.BeforeSecrets));
            }

            foreach (var resource in desired)
            {
                sequence++;
                var read = await apisix.GetResourceAsync(
                    connection,
                    ReleaseCompensation.ApiKind(resource.Kind),
                    resource.ResourceId,
                    cancellationToken);

                var sanitized = read.Ok && read.Value is not null
                    ? ObservedSanitizer.Sanitize(
                        resource.Kind,
                        read.Value,
                        schemas.Select(resource.Kind == SnapshotResourceKinds.StreamRoute))
                    : null;

                var ok = sanitized is not null
                         && ApisixVerification.MatchesManaged(resource.Body, sanitized);

                steps.Add(StepJson(sequence, ReleaseStepPhases.Verify, ReleaseStepActions.Verify, resource.Kind, resource.ResourceId, read.StatusCode, ok ? null : "读回不一致。", null));

                if (!ok)
                {
                    var compensated = await CompensateAsync(
                        connection,
                        release,
                        applied,
                        sequence,
                        steps,
                        cancellationToken);

                    return await FinishAsync(
                        run,
                        compensated ? ReconcileRunStatuses.Failed : ReconcileRunStatuses.Inconsistent,
                        $"{resource.Kind} {resource.ResourceId} 读回不一致。",
                        steps,
                        actor,
                        cancellationToken);
                }

                var liveKey = ApisixObservedReader.Key(resource.Kind, resource.ResourceId);
                liveBodies[liveKey] = sanitized!;
                liveIndexes[liveKey] = read.ModifiedIndex;
            }

            await applier.PersistObservedAsync(
                deploymentId,
                ReleaseScopes.Full,
                desired,
                liveBodies,
                liveIndexes,
                cancellationToken);

            var now = clock.UtcNow;
            await db.GatewayDeployments
                .Where(x => x.Id == deploymentId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.AppliedReleaseId, release.Id)
                        .SetProperty(x => x.TargetReleaseId, release.Id)
                        .SetProperty(x => x.UpdatedAt, now),
                    cancellationToken);

            return await FinishAsync(run, ReconcileRunStatuses.Converged, null, steps, actor, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 预检/解析等异常不能把运行记录留在 running，否则自动收敛与页面都会误判。
            return await FinishAsync(
                run,
                ReconcileRunStatuses.Failed,
                $"收敛失败：{ex.Message}",
                steps,
                actor,
                cancellationToken);
        }
        finally
        {
            heartbeatSource.Cancel();

            try
            {
                await heartbeat;
            }
            catch (OperationCanceledException)
            {
                // 正常结束。
            }

            await leases.ReleaseAsync(deploymentId, owner, CancellationToken.None);
        }
    }
}
