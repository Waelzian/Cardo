using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 发布执行器：远程预检 → 抢部署租约 → 设置目标发布 → 读取 observed → 资源级 apply
/// → 读回验证 → 收尾（观测/route_policies/applied）。失败按步骤补偿；
/// 取消、租约丢失与结果未知分别进入 cancelled / inconsistent。
/// </summary>
public sealed class ReleaseExecutor(
    CardoDbContext db,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    ApisixObservedReader observedReader,
    ApisixPrecheckService precheck,
    ReleaseApplier applier,
    ReleaseVerification verification,
    ReleaseCompensation compensation,
    ReleaseSnapshotLoader loader,
    PluginPolicyService pluginPolicies,
    SecretScrubber scrubber,
    ClusterLeaseStore leases,
    AuditEventWriter audit,
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<ReleaseExecutor> logger)
{
    public async Task ExecuteAsync(Guid releaseId, string executorId, CancellationToken cancellationToken)
    {
        var release = await db.GatewayReleases
            .FirstOrDefaultAsync(x => x.Id == releaseId, cancellationToken);

        if (release is null || release.Status != ReleaseStatuses.Applying)
        {
            return;
        }

        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == release.DeploymentId && x.DeletedAt == null, cancellationToken);

        var keys = await credentials.FindAsync(release.DeploymentId, cancellationToken);
        var snapshot = release.SnapshotId is { } snapshotId
            ? await db.ConfigSnapshots
                .FirstOrDefaultAsync(x => x.Id == snapshotId, cancellationToken)
            : null;

        if (deployment is null || keys is null || snapshot is null)
        {
            await BlockAsync(release, [new CompileIssue("credential_missing", "缺少部署、凭据或快照。")], [], cancellationToken);
            return;
        }

        var desired = await loader.LoadDesiredAsync(snapshot, release.Scope, cancellationToken);

        if (desired is null)
        {
            await InconsistentAsync(release, "快照资源无法解析。", resetTarget: true, cancellationToken);
            return;
        }

        var schemas = await pluginPolicies.GetSchemaSetAsync(release.DeploymentId, cancellationToken);
        var priorSecrets = await loader.LoadPriorSecretsAsync(deployment.AppliedReleaseId, cancellationToken);
        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);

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
            await BlockAsync(release, remote.Issues, remote.Warnings, cancellationToken);
            return;
        }

        if (!await leases.TryAcquireAsync(release.DeploymentId, executorId, cancellationToken))
        {
            await InconsistentAsync(release, "部署租约被其他发布或收敛任务占用。", resetTarget: false, cancellationToken);
            return;
        }

        using var heartbeatSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var control = new ReleaseControl();
        var heartbeat = HeartbeatAsync(
            release.Id,
            release.DeploymentId,
            executorId,
            control,
            heartbeatSource.Token);

        try
        {
            await SetTargetAsync(release.DeploymentId, release.Id, cancellationToken);

            release.Validation = JsonSerializer.Serialize(new
            {
                blocking = Array.Empty<object>(),
                warnings = remote.Warnings,
                version = remote.Version,
                plugin_count = remote.PluginCount,
                scope = release.Scope,
            });
            await db.SaveChangesAsync(cancellationToken);

            var observed = await observedReader.ReadAsync(
                connection,
                release.DeploymentId,
                schemas,
                cancellationToken);

            if (release.Scope != ReleaseScopes.Full)
            {
                observed = FilterObserved(observed, release.Scope);
            }

            var apply = await applier.ApplyAsync(
                release,
                desired,
                observed,
                priorSecrets,
                connection,
                schemas,
                control,
                0,
                cancellationToken);

            if (!apply.Success)
            {
                if (apply.LeaseLost)
                {
                    await MarkInconsistentAsync(
                        release,
                        "部署租约已被其他任务接管，发布中止。",
                        resetTarget: false,
                        cancellationToken);
                    return;
                }

                if (apply.Cancelled)
                {
                    await FailAndCompensateAsync(
                        release,
                        apply.Executed,
                        connection,
                        schemas,
                        apply.NextSequence,
                        "发布已按请求取消。",
                        cancelled: true,
                        cancellationToken);
                    return;
                }

                if (apply.Inconsistent)
                {
                    await MarkInconsistentAsync(release, apply.Error ?? "结果未知。", resetTarget: true, cancellationToken);
                    return;
                }

                await FailAndCompensateAsync(
                    release,
                    apply.Executed,
                    connection,
                    schemas,
                    apply.NextSequence,
                    apply.Error ?? "apply 失败。",
                    cancelled: false,
                    cancellationToken);
                return;
            }

            if (control.LeaseLost)
            {
                await MarkInconsistentAsync(
                    release,
                    "部署租约已被其他任务接管，发布中止。",
                    resetTarget: false,
                    cancellationToken);
                return;
            }

            var verify = await verification.VerifyAsync(
                release,
                desired,
                connection,
                schemas,
                apply.NextSequence,
                cancellationToken);

            if (!verify.Success)
            {
                await FailAndCompensateAsync(
                    release,
                    apply.Executed,
                    connection,
                    schemas,
                    apply.NextSequence + desired.Count,
                    verify.Error ?? "读回验证失败。",
                    cancelled: false,
                    cancellationToken);
                return;
            }

            var finalized = await FinalizeWithScopeAsync(release.Id, cancellationToken);

            if (!finalized.Success)
            {
                var message = $"数据面已生效但本地收尾失败：{finalized.Error ?? "未知原因"}。可修复后重试收尾。";
                await RecordFinalizeFailureWithScopeAsync(release.Id, message, cancellationToken);
                await MarkInconsistentAsync(release, message, resetTarget: false, cancellationToken);
                return;
            }

            release.Status = ReleaseStatuses.Converged;
            release.FailureSummary = null;
            release.CompletedAt = clock.UtcNow;
            await WriteAuditAsync("gateway.release.converged", release, cancellationToken);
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
                // 正常停机。
            }

            await leases.ReleaseAsync(release.DeploymentId, executorId, CancellationToken.None);
        }
    }

    private async Task FailAndCompensateAsync(
        GatewayRelease release,
        IReadOnlyList<ReleaseStep> executed,
        ApisixConnection connection,
        PluginSchemaSet schemas,
        int sequenceStart,
        string error,
        bool cancelled,
        CancellationToken cancellationToken)
    {
        var compensated = await compensation.CompensateAsync(
            release,
            executed,
            connection,
            schemas,
            sequenceStart,
            cancellationToken);

        release.FailureSummary = scrubber.ScrubAndTruncate(error);
        release.CompletedAt = clock.UtcNow;

        if (compensated)
        {
            release.Status = cancelled ? ReleaseStatuses.Cancelled : ReleaseStatuses.RolledBack;
            await ResetTargetAsync(release, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync(
                cancelled ? "gateway.release.cancelled" : "gateway.release.rolled_back",
                release,
                cancellationToken);
            return;
        }

        release.Status = ReleaseStatuses.Inconsistent;
        await ResetTargetAsync(release, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.inconsistent", release, cancellationToken);
    }

    private async Task BlockAsync(
        GatewayRelease release,
        IReadOnlyList<CompileIssue> issues,
        IReadOnlyList<string> warnings,
        CancellationToken cancellationToken)
    {
        release.Status = ReleaseStatuses.Blocked;
        release.FailureSummary = scrubber.ScrubAndTruncate(
            issues.FirstOrDefault()?.Message ?? "远程预检未通过。");
        release.Validation = JsonSerializer.Serialize(new
        {
            blocking = issues.Select(x => new { code = x.Code, message = x.Message, kind = x.Kind, resourceId = x.ResourceId }),
            warnings,
        });
        release.CompletedAt = clock.UtcNow;
        await ResetTargetAsync(release, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.blocked", release, cancellationToken);
    }

    private async Task InconsistentAsync(
        GatewayRelease release,
        string error,
        bool resetTarget,
        CancellationToken cancellationToken)
        => await MarkInconsistentAsync(release, error, resetTarget, cancellationToken);

    private async Task MarkInconsistentAsync(
        GatewayRelease release,
        string error,
        bool resetTarget,
        CancellationToken cancellationToken)
    {
        release.Status = ReleaseStatuses.Inconsistent;
        release.FailureSummary = scrubber.ScrubAndTruncate(error);
        release.CompletedAt = clock.UtcNow;

        if (resetTarget)
        {
            await ResetTargetAsync(release, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.inconsistent", release, cancellationToken);
    }

    private async Task<FinalizeOutcome> FinalizeWithScopeAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var finalizer = scope.ServiceProvider.GetRequiredService<ReleaseFinalizer>();
        return await finalizer.FinalizeWithRetryAsync(releaseId, cancellationToken);
    }

    private async Task RecordFinalizeFailureWithScopeAsync(
        Guid releaseId,
        string error,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var finalizer = scope.ServiceProvider.GetRequiredService<ReleaseFinalizer>();
            await finalizer.RecordFailureAsync(releaseId, error, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "记录发布 {ReleaseId} 收尾失败步骤时出错。", releaseId);
        }
    }

    private Task SetTargetAsync(Guid deploymentId, Guid releaseId, CancellationToken cancellationToken)
        => db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.TargetReleaseId, releaseId)
                    .SetProperty(x => x.UpdatedAt, clock.UtcNow),
                cancellationToken);

    private Task ResetTargetAsync(GatewayRelease release, CancellationToken cancellationToken)
        => db.GatewayDeployments
            .Where(x => x.Id == release.DeploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.TargetReleaseId, x => x.AppliedReleaseId)
                    .SetProperty(x => x.UpdatedAt, clock.UtcNow),
                cancellationToken);

    private static Dictionary<string, ObservedState> FilterObserved(
        Dictionary<string, ObservedState> observed,
        string scope)
        => observed
            .Where(x => scope == ReleaseScopes.Certificates
                ? x.Value.Kind == SnapshotResourceKinds.Ssl
                : x.Value.Kind == SnapshotResourceKinds.Credential)
            .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);

    private async Task HeartbeatAsync(
        Guid releaseId,
        Guid deploymentId,
        string executorId,
        ReleaseControl control,
        CancellationToken cancellationToken)
    {
        var failures = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var heartbeatDb = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
                var heartbeatLeases = scope.ServiceProvider.GetRequiredService<ClusterLeaseStore>();

                var renewed = await heartbeatLeases.RenewAsync(deploymentId, executorId, cancellationToken);

                if (!renewed)
                {
                    control.MarkLeaseLost();
                    logger.LogWarning("发布 {ReleaseId} 的部署租约已丢失，执行将中止。", releaseId);
                    return;
                }

                var cancelRequested = await heartbeatDb.GatewayReleases
                    .Where(x => x.Id == releaseId && x.Status == ReleaseStatuses.Applying)
                    .Select(x => x.CancelRequestedAt != null)
                    .FirstOrDefaultAsync(cancellationToken);

                if (cancelRequested)
                {
                    control.RequestCancel();
                }

                await heartbeatDb.GatewayReleases
                    .Where(x => x.Id == releaseId
                                && x.Status == ReleaseStatuses.Applying
                                && x.ExecutorId == executorId)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(x => x.HeartbeatAt, clock.UtcNow),
                        cancellationToken);

                failures = 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // 一次瞬时数据库错误不能让心跳永久退出：租约过期后其他实例会接管，
                // 本执行器若继续写 APISIX 就会双写。累计失败超过租约窗口即主动放弃。
                failures++;
                logger.LogWarning(
                    ex,
                    "发布 {ReleaseId} 心跳更新失败（连续 {Failures} 次）。",
                    releaseId,
                    failures);

                if (failures >= 4)
                {
                    control.MarkLeaseLost();
                    logger.LogError("发布 {ReleaseId} 心跳连续失败，租约可能已过期，停止执行。", releaseId);
                    return;
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private Task WriteAuditAsync(string action, GatewayRelease release, CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            release.CreatedBy,
            null,
            "gateway_release",
            release.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = release.DeploymentId,
                status = release.Status,
                version = release.Version,
                scope = release.Scope,
                failure = release.FailureSummary,
            }),
            null,
            cancellationToken);
}
