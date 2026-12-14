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
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 人工 reconcile：按部署的目标发布快照重新 apply + 读回验证。
/// 不创建发布、不改草稿、不分配新版本；失败按已写步骤补偿。
/// </summary>
public sealed class ReconcileService(
    CardoDbContext db,
    DeploymentService deployments,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    ApisixObservedReader observedReader,
    ApisixPrecheckService precheck,
    IGatewayDataPlane apisix,
    PluginPolicyService pluginPolicies,
    ReleaseApplier applier,
    Security.SecretScrubber scrubber,
    Security.GatewaySecretProtector protector,
    ClusterLeaseStore leases,
    IServiceScopeFactory scopeFactory,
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
            if (operation.Action == ReleaseStepActions.Update)
            {
                var guard = await ResourceWriteGuard.CheckAsync(
                    apisix,
                    connection,
                    ReleaseCompensation.ApiKind(operation.Kind),
                    operation.ResourceId,
                    operation.ExpectedModifiedIndex,
                    cancellationToken);

                if (guard is not null)
                {
                    steps.Add(StepJson(
                        sequence,
                        ReleaseStepPhases.Apply,
                        operation.Action,
                        operation.Kind,
                        operation.ResourceId,
                        null,
                        guard,
                        null));
                    return (false, guard);
                }
            }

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
                    WithSecrets(operation.After!, operation.Secrets),
                    cancellationToken);

            steps.Add(StepJson(
                sequence,
                ReleaseStepPhases.Apply,
                operation.Action,
                operation.Kind,
                operation.ResourceId,
                result.StatusCode,
                scrubber.ScrubAndTruncate(result.Error, operation.Secrets),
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
                scrubber.ScrubAndTruncate(ex.Message),
                null));

            return (false, scrubber.ScrubAndTruncate(ex.Message));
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
                if (step.Before is not null && ContainsMarker(WithSecrets(step.Before, step.BeforeSecrets)))
                {
                    allSucceeded = false;
                    steps.Add(StepJson(
                        sequence,
                        ReleaseStepPhases.Compensate,
                        ReleaseStepActions.Update,
                        step.Kind,
                        step.ResourceId,
                        null,
                        "密钥占位符无法还原，已跳过补偿。",
                        CompensationStatuses.Failed));
                    continue;
                }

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
                        WithSecrets(step.Before, step.BeforeSecrets),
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

    private async Task HeartbeatAsync(
        Guid deploymentId,
        string owner,
        ReleaseControl control,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                using var scope = scopeFactory.CreateScope();
                var heartbeatLeases = scope.ServiceProvider.GetRequiredService<ClusterLeaseStore>();

                if (!await heartbeatLeases.RenewAsync(deploymentId, owner, cancellationToken))
                {
                    control.MarkLeaseLost();
                    return;
                }

                await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // 正常结束。
        }
    }

    private static bool ContainsMarker(JsonNode node)
        => node switch
        {
            JsonObject obj => obj.Any(x => ContainsMarker(x.Value!)),
            JsonArray array => array.Any(x => x is not null && ContainsMarker(x)),
            JsonValue value => value.TryGetValue<string>(out var text) && SecretMarker.IsAnyMarker(text),
            _ => false,
        };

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

    private sealed record Operation(
        string Action,
        string Kind,
        string ResourceId,
        JsonNode? Before,
        JsonNode? After,
        string? Error,
        IReadOnlyList<CompiledSecret> Secrets,
        IReadOnlyList<CompiledSecret> BeforeSecrets,
        long? ExpectedModifiedIndex);

    private sealed record AppliedStep(
        string Kind,
        string ResourceId,
        JsonNode? Before,
        IReadOnlyList<CompiledSecret> BeforeSecrets);
}
