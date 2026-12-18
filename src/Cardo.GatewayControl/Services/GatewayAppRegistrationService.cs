using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 应用商店网关应用的自动注册编排：按来源应用部署全量同步。
/// 运行中的应用交给 <see cref="GatewayAppRegistryWriter"/> 登记；停止时标记不可达；
/// 来源消失时软删除登记。不调用 APISIX Admin API。
/// </summary>
public sealed class GatewayAppRegistrationService(
    CardoDbContext db,
    IAppGatewayDeploymentSource source,
    GatewayAppRegistryWriter writer,
    GatewaySidecarEnrollmentService sidecar,
    GatewayAgentSessionHub sessions,
    AuditEventWriter audit,
    IClock clock,
    ILogger<GatewayAppRegistrationService> logger)
{
    public const string SourceStoppedError = "source_app_stopped";

    public async Task SyncAsync(CancellationToken cancellationToken = default)
    {
        var runtimes = await source.ListGatewayDeploymentsAsync(cancellationToken);
        var runtimeById = runtimes.ToDictionary(x => x.AppDeploymentId);

        await RemoveMissingAsync(runtimeById, cancellationToken);

        foreach (var runtime in runtimes)
        {
            try
            {
                var existing = await db.GatewayDeployments
                    .Include(x => x.Credential)
                    .FirstOrDefaultAsync(
                        x => x.SourceAppDeploymentId == runtime.AppDeploymentId && x.DeletedAt == null,
                        cancellationToken);

                if (runtime.Status == AppDeploymentStatuses.Stopped)
                {
                    if (existing is not null)
                    {
                        await MarkStoppedAsync(existing, cancellationToken);
                    }

                    continue;
                }

                if (runtime.Status == AppDeploymentStatuses.Running)
                {
                    await writer.UpsertAsync(existing, runtime, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "同步应用部署 {DeploymentId} 的网关登记失败。", runtime.AppDeploymentId);
                // 单个应用失败不能阻断其余应用；清空跟踪状态，避免污染后续保存。
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task RemoveMissingAsync(
        IReadOnlyDictionary<Guid, AppGatewayRuntime> runtimeById,
        CancellationToken cancellationToken)
    {
        var linked = await db.GatewayDeployments
            .Where(x => x.DeletedAt == null && x.SourceAppDeploymentId != null)
            .ToListAsync(cancellationToken);

        foreach (var deployment in linked)
        {
            if (runtimeById.ContainsKey(deployment.SourceAppDeploymentId!.Value))
            {
                continue;
            }

            var now = clock.UtcNow;
            deployment.DeletedAt = now;
            deployment.UpdatedAt = now;

            var instanceIds = await db.GatewayInstances
                .Where(x => x.DeploymentId == deployment.Id && x.DeletedAt == null)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            if (instanceIds.Count > 0)
            {
                var agentIds = await db.GatewayAgents
                    .Where(x => x.InstanceId != null
                                && instanceIds.Contains(x.InstanceId.Value)
                                && x.Status != GatewayAgentStatuses.Revoked)
                    .Select(x => x.Id)
                    .ToListAsync(cancellationToken);

                await db.GatewayEndpoints
                    .Where(x => instanceIds.Contains(x.InstanceId) && x.DeletedAt == null)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.DeletedAt, now)
                            .SetProperty(x => x.UpdatedAt, now)
                            .SetProperty(x => x.Enabled, false),
                        cancellationToken);

                await db.GatewayInstances
                    .Where(x => instanceIds.Contains(x.Id))
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.DeletedAt, now)
                            .SetProperty(x => x.UpdatedAt, now)
                            .SetProperty(x => x.Enabled, false)
                            .SetProperty(x => x.LastHealthStatus, "disabled")
                            .SetProperty(x => x.LastHealthError, SourceStoppedError),
                        cancellationToken);

                if (agentIds.Count > 0)
                {
                    await db.GatewayAgents
                        .Where(x => agentIds.Contains(x.Id))
                        .ExecuteUpdateAsync(
                            setters => setters
                                .SetProperty(x => x.Status, GatewayAgentStatuses.Revoked)
                                .SetProperty(x => x.RevokedAt, now)
                                .SetProperty(x => x.InstanceId, (Guid?)null)
                                .SetProperty(x => x.UpdatedAt, now),
                            cancellationToken);

                    await db.GatewayAgentCommands
                        .Where(x => agentIds.Contains(x.AgentId)
                                    && (x.Status == AgentCommandStatuses.Queued
                                        || x.Status == AgentCommandStatuses.Claimed))
                        .ExecuteUpdateAsync(
                            setters => setters
                                .SetProperty(x => x.Status, AgentCommandStatuses.Canceled)
                                .SetProperty(x => x.FinishedAt, now),
                            cancellationToken);
                }
            }

            await db.GatewayAgentEnrollmentTokens
                .Where(x => x.DeploymentId == deployment.Id && x.UsedAt == null)
                .ExecuteDeleteAsync(cancellationToken);

            await db.SaveChangesAsync(cancellationToken);

            if (instanceIds.Count > 0)
            {
                var revokedAgentIds = await db.GatewayAgents
                    .Where(x => x.DeploymentId == deployment.Id && x.Status == GatewayAgentStatuses.Revoked)
                    .Select(x => x.Id)
                    .ToListAsync(cancellationToken);

                foreach (var agentId in revokedAgentIds)
                {
                    await sessions.TerminateAsync(agentId, "revoked", closeStream: true, cancellationToken);
                }
            }

            await audit.WriteAsync(
                "gateway.app_deployment.unregistered",
                null,
                "system",
                "gateway_deployment",
                deployment.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    source_app_deployment_id = deployment.SourceAppDeploymentId,
                    name = deployment.Name,
                }),
                null,
                cancellationToken,
                actorType: "system");

            await sidecar.TryRemoveForDeploymentAsync(deployment, removeVolume: true, cancellationToken);
        }
    }

    /// <summary>应用停止：把已有网关标记为不可达，等待恢复运行后由探测刷新。</summary>
    private async Task MarkStoppedAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        var wasUnreachable = deployment.LastHealthStatus == DeploymentHealthStatuses.Unreachable;

        if (wasUnreachable && deployment.LastHealthError == SourceStoppedError)
        {
            return;
        }

        var now = clock.UtcNow;
        deployment.LastHealthStatus = DeploymentHealthStatuses.Unreachable;
        deployment.LastHealthLatencyMs = null;
        deployment.LastHealthError = SourceStoppedError;
        deployment.LastHealthAt = now;
        deployment.UpdatedAt = now;

        await db.GatewayInstances
            .Where(x => x.DeploymentId == deployment.Id && x.DeletedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Enabled, false)
                    .SetProperty(x => x.LastHealthStatus, DeploymentHealthStatuses.Unreachable)
                    .SetProperty(x => x.LastHealthLatencyMs, (int?)null)
                    .SetProperty(x => x.LastHealthError, SourceStoppedError)
                    .SetProperty(x => x.LastHealthAt, now)
                    .SetProperty(x => x.UpdatedAt, now),
                cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        if (wasUnreachable)
        {
            return;
        }

        await audit.WriteAsync(
            "gateway.app_deployment.source_stopped",
            null,
            "system",
            "gateway_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                source_app_deployment_id = deployment.SourceAppDeploymentId,
                error = SourceStoppedError,
            }),
            null,
            cancellationToken,
            actorType: "system");

        await sidecar.TryRemoveForDeploymentAsync(deployment, removeVolume: false, cancellationToken);
    }
}