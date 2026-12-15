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
public sealed partial class ReleaseExecutor(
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
}
