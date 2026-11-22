using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 人工 reconcile：按部署的目标发布快照重新 apply + 读回验证。
/// 不创建发布、不改草稿、不分配新版本；失败按已写步骤补偿。
/// </summary>
public sealed class ReconcileService(
    CardoDbContext db,
    DeploymentService deployments,
    DeploymentCredentialStore credentials,
    ApisixObservedReader observedReader,
    ApisixPrecheckService precheck,
    ApisixAdminClient apisix,
    ClusterLeaseStore leases,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<ReconcileRunResponse>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        var source = db.ReconcileRuns.Where(x => x.DeploymentId == deploymentId);
        var total = await source.CountAsync(cancellationToken);
        var runs = await source
            .OrderByDescending(x => x.StartedAt)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<ReconcileRunResponse>(runs.Select(ToResponse).ToList(), total);
    }

    public async Task<ReconcileRunResponse> ReconcileAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);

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

        try
        {
            var keys = await credentials.FindAsync(deploymentId, cancellationToken);

            if (keys is null)
            {
                return await FinishAsync(run, ReconcileRunStatuses.Failed, "缺少部署凭据。", steps, actor, cancellationToken);
            }

            var desired = ParseDesired(snapshot);

            if (desired is null)
            {
                return await FinishAsync(run, ReconcileRunStatuses.Failed, "快照资源无法解析。", steps, actor, cancellationToken);
            }

            var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
            var remote = await precheck.CheckAsync(
                deployment,
                desired.Select(x => new CompiledResource(x.Kind, x.ResourceId, (JsonObject)x.Body, x.Hash)).ToList(),
                cancellationToken);

            if (!remote.Ok)
            {
                var error = remote.Issues.FirstOrDefault()?.Message ?? "远程预检未通过。";
                return await FinishAsync(run, ReconcileRunStatuses.Failed, error, steps, actor, cancellationToken);
            }

            var observed = await observedReader.ReadAsync(connection, deploymentId, cancellationToken);
            var sequence = 0;

            foreach (var operation in BuildOperations(desired, observed))
            {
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

                applied.Add(new AppliedStep(operation.Kind, operation.ResourceId, operation.Before));
            }

            foreach (var resource in desired)
            {
                sequence++;
                var read = await apisix.GetResourceAsync(
                    connection,
                    ReleaseCompensation.ApiKind(resource.Kind),
                    resource.ResourceId,
                    cancellationToken);

                var ok = read.Ok
                         && read.Value is not null
                         && ApisixVerification.Matches(resource.Body, read.Value);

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
            }

            deployment.AppliedReleaseId = release.Id;
            deployment.UpdatedAt = clock.UtcNow;
            return await FinishAsync(run, ReconcileRunStatuses.Converged, null, steps, actor, cancellationToken);
        }
        finally
        {
            await leases.ReleaseAsync(deploymentId, owner, CancellationToken.None);
        }
    }

    private async Task<(bool Ok, string? Error)> ExecuteAsync(
        ApisixConnection connection,
        GatewayRelease release,
        Operation operation,
        int sequence,
        List<JsonObject> steps,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = operation.Action == ReleaseStepActions.Delete
                ? await apisix.DeleteResourceAsync(
                    connection,
                    ReleaseCompensation.ApiKind(operation.Kind),
                    operation.ResourceId,
                    cancellationToken)
                : await apisix.PutResourceAsync(
                    connection,
                    ReleaseCompensation.ApiKind(operation.Kind),
                    operation.ResourceId,
                    operation.After!,
                    cancellationToken);

            steps.Add(StepJson(
                sequence,
                ReleaseStepPhases.Apply,
                operation.Action,
                operation.Kind,
                operation.ResourceId,
                result.StatusCode,
                result.Error,
                null));

            return (result.Ok, result.Error);
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            steps.Add(StepJson(
                sequence,
                ReleaseStepPhases.Apply,
                operation.Action,
                operation.Kind,
                operation.ResourceId,
                null,
                ex.Message,
                null));

            return (false, ex.Message);
        }
    }

    private async Task<bool> CompensateAsync(
        ApisixConnection connection,
        GatewayRelease release,
        IReadOnlyList<AppliedStep> applied,
        int sequence,
        List<JsonObject> steps,
        CancellationToken cancellationToken)
    {
        var allSucceeded = true;

        foreach (var step in applied.Reverse())
        {
            sequence++;

            try
            {
                var result = step.Before is null
                    ? await apisix.DeleteResourceAsync(
                        connection,
                        ReleaseCompensation.ApiKind(step.Kind),
                        step.ResourceId,
                        cancellationToken)
                    : await apisix.PutResourceAsync(
                        connection,
                        ReleaseCompensation.ApiKind(step.Kind),
                        step.ResourceId,
                        step.Before,
                        cancellationToken);

                if (!result.Ok)
                {
                    allSucceeded = false;
                }

                steps.Add(StepJson(
                    sequence,
                    ReleaseStepPhases.Compensate,
                    step.Before is null ? ReleaseStepActions.Delete : ReleaseStepActions.Update,
                    step.Kind,
                    step.ResourceId,
                    result.StatusCode,
                    result.Error,
                    result.Ok ? CompensationStatuses.Succeeded : CompensationStatuses.Failed));
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                allSucceeded = false;
                steps.Add(StepJson(
                    sequence,
                    ReleaseStepPhases.Compensate,
                    step.Before is null ? ReleaseStepActions.Delete : ReleaseStepActions.Update,
                    step.Kind,
                    step.ResourceId,
                    null,
                    ex.Message,
                    CompensationStatuses.Failed));
            }
        }

        return allSucceeded;
    }

    private async Task<ReconcileRunResponse> FinishAsync(
        ReconcileRun run,
        string status,
        string? error,
        List<JsonObject> steps,
        Actor actor,
        CancellationToken cancellationToken)
    {
        run.Status = status;
        run.ErrorSummary = error is null || error.Length <= 1000 ? error : error[..1000];
        run.Steps = new JsonArray(steps.Select(x => (JsonNode)x.DeepClone()).ToArray()).ToJsonString();
        run.CompletedAt = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            status == ReconcileRunStatuses.Converged ? "gateway.reconcile.succeeded" : "gateway.reconcile.failed",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            run.DeploymentId.ToString(),
            JsonSerializer.Serialize(new { run_id = run.Id, status, error }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(run);
    }

    private static List<DesiredResource>? ParseDesired(ConfigSnapshot snapshot)
    {
        var result = new List<DesiredResource>();

        foreach (var resource in snapshot.Resources)
        {
            try
            {
                var body = JsonNode.Parse(resource.Body);
                if (body is null)
                {
                    return null;
                }

                result.Add(new DesiredResource(resource.Kind, resource.ResourceId, body, resource.Hash));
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
        IReadOnlyDictionary<string, ObservedState> observed)
    {
        var operations = new List<Operation>();

        foreach (var resource in desired.Where(x => x.Kind == "upstream")
                     .Concat(desired.Where(x => x.Kind == "route")))
        {
            if (!observed.TryGetValue(ApisixObservedReader.Key(resource.Kind, resource.ResourceId), out var current))
            {
                operations.Add(new Operation(
                    ReleaseStepActions.Create,
                    resource.Kind,
                    resource.ResourceId,
                    null,
                    resource.Body,
                    null));
                continue;
            }

            if (!ApisixVerification.Matches(resource.Body, current.Body))
            {
                operations.Add(new Operation(
                    ReleaseStepActions.Update,
                    resource.Kind,
                    resource.ResourceId,
                    ApisixObservedReader.SanitizeBefore(current.Body),
                    resource.Body,
                    null));
            }
        }

        foreach (var current in observed.Values
                     .Where(x => x.Kind == "route"
                                 && desired.All(d => d.Kind != "route" || d.ResourceId != x.ResourceId)))
        {
            operations.Add(new Operation(
                ReleaseStepActions.Delete,
                current.Kind,
                current.ResourceId,
                ApisixObservedReader.SanitizeBefore(current.Body),
                null,
                null));
        }

        foreach (var current in observed.Values
                     .Where(x => x.Kind == "upstream"
                                 && desired.All(d => d.Kind != "upstream" || d.ResourceId != x.ResourceId)))
        {
            operations.Add(new Operation(
                ReleaseStepActions.Delete,
                current.Kind,
                current.ResourceId,
                ApisixObservedReader.SanitizeBefore(current.Body),
                null,
                null));
        }

        return operations;
    }

    private static JsonObject StepJson(
        int sequence,
        string phase,
        string action,
        string kind,
        string resourceId,
        int? httpStatus,
        string? error,
        string? compensationStatus)
        => new()
        {
            ["sequence"] = sequence,
            ["phase"] = phase,
            ["action"] = action,
            ["kind"] = kind,
            ["resourceId"] = resourceId,
            ["httpStatus"] = httpStatus,
            ["error"] = error,
            ["compensationStatus"] = compensationStatus,
        };

    private static ReconcileRunResponse ToResponse(ReconcileRun run)
    {
        JsonArray steps;

        try
        {
            steps = JsonNode.Parse(run.Steps) as JsonArray ?? [];
        }
        catch (JsonException)
        {
            steps = [];
        }

        return new ReconcileRunResponse(
            run.Id,
            run.DeploymentId,
            run.ReleaseId,
            run.Status,
            run.StartedAt,
            run.CompletedAt,
            run.ErrorSummary,
            steps);
    }

    private sealed record Operation(
        string Action,
        string Kind,
        string ResourceId,
        JsonNode? Before,
        JsonNode? After,
        string? Error);

    private sealed record AppliedStep(string Kind, string ResourceId, JsonNode? Before);
}
