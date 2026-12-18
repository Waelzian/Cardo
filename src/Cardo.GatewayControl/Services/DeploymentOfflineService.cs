using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署下线：停用 route_policies，按逆序删除数据面受管资源，再软删除部署并保留记录。
/// APISIX 不可达或删除失败时阻断下线，不做“假下线”。
/// </summary>
public sealed class DeploymentOfflineService(
    CardoDbContext db,
    DeploymentService deployments,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    ApisixObservedReader observedReader,
    PluginPolicyService pluginPolicies,
    IGatewayDataPlane apisix,
    ClusterLeaseStore leases,
    GatewayAgentSessionHub sessions,
    IServiceScopeFactory scopeFactory,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task OfflineAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(id, cancellationToken);

        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == id
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "deployment_has_active_release",
                "该部署有进行中的发布，请等待完成或失败后再下线。");
        }

        var owner = $"offline:{Guid.CreateVersion7()}";

        if (!await leases.TryAcquireAsync(id, owner, cancellationToken))
        {
            throw BusinessErrorException.Conflict("deployment_busy", "该部署正在被发布或收敛任务占用。");
        }

        try
        {
            if (deployment.Kind == GatewayKinds.External)
            {
                await DeregisterExternalAsync(deployment, actor, cancellationToken);
                return;
            }

            using var heartbeatSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var control = new ReleaseControl();
            var heartbeat = HeartbeatAsync(id, owner, control, heartbeatSource.Token);

            try
            {
                var keys = await credentials.FindAsync(id, cancellationToken)
                       ?? throw BusinessErrorException.Conflict(
                           "credential_missing",
                           "缺少部署 Admin/Viewer 凭据，无法下线数据面资源。");

            var connection = new ApisixConnection(
                await adminEndpoints.ResolveAsync(deployment, cancellationToken),
                keys.AdminKey,
                keys.ViewerKey);
            var schemas = await pluginPolicies.GetSchemaSetAsync(id, cancellationToken);
            Dictionary<string, ObservedState> observed;

            try
            {
                observed = await observedReader.ReadAsync(connection, id, schemas, cancellationToken);
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                throw BusinessErrorException.Conflict(
                    "data_plane_unreachable",
                    $"无法读取数据面受管资源：{ex.Message}。请确认 APISIX 可达后重试。");
            }

            var deleted = 0;

            foreach (var resource in observed.Values
                         .OrderByDescending(x => SnapshotResourceKinds.Order(x.Kind))
                         .ThenByDescending(x => x.ResourceId, StringComparer.Ordinal))
            {
                if (control.LeaseLost)
                {
                    throw BusinessErrorException.Conflict(
                        "lease_lost",
                        "部署租约已被其他任务接管，下线中止；已删除的资源需人工确认。");
                }

                var result = await apisix.DeleteResourceAsync(
                    connection,
                    ReleaseCompensation.ApiKind(resource.Kind),
                    resource.ResourceId,
                    cancellationToken);

                if (!result.Ok)
                {
                    throw BusinessErrorException.Conflict(
                        "offline_failed",
                        $"删除 {resource.Kind} {resource.ResourceId} 失败：{result.Error}");
                }

                deleted++;
            }

            var now = clock.UtcNow;

            await db.GatewayRoutePolicies
                .Where(x => x.DeploymentId == id)
                .ExecuteDeleteAsync(cancellationToken);

            db.ObservedResources.RemoveRange(
                await db.ObservedResources
                    .Where(x => x.DeploymentId == id)
                    .ToListAsync(cancellationToken));

            foreach (var report in await db.DriftReports
                         .Where(x => x.DeploymentId == id && x.Status == DriftReportStatuses.Open)
                         .ToListAsync(cancellationToken))
            {
                report.Status = DriftReportStatuses.Resolved;
                report.ResolvedAt = now;
            }

            deployment.DeletedAt = now;
            deployment.UpdatedAt = now;
            var agentIds = await RevokeAgentsForOfflineAsync(id, now, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);

            foreach (var agentId in agentIds)
            {
                await sessions.TerminateAsync(agentId, "revoked", closeStream: true, cancellationToken);
            }

            await audit.WriteAsync(
                "gateway.deployment.offlined",
                actor.Id,
                actor.Name,
                "gateway_deployment",
                id.ToString(),
                JsonSerializer.Serialize(new { deleted_resources = deleted }),
                actor.IpAddress,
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
            }
        }
        finally
        {
            await leases.ReleaseAsync(id, owner, CancellationToken.None);
        }
    }

    /// <summary>
    /// 外部网关注销：只移除 Cardo 注册，不读取凭据、不访问 Admin API、不删除数据面资源。
    /// 运营方保留 APISIX 上的配置并自行清理。
    /// </summary>
    private async Task DeregisterExternalAsync(
        GatewayDeployment deployment,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        foreach (var report in await db.DriftReports
                     .Where(x => x.DeploymentId == deployment.Id && x.Status == DriftReportStatuses.Open)
                     .ToListAsync(cancellationToken))
        {
            report.Status = DriftReportStatuses.Resolved;
            report.ResolvedAt = now;
        }

        var agentIds = await RevokeAgentsForOfflineAsync(deployment.Id, now, cancellationToken);

        deployment.DeletedAt = now;
        deployment.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        foreach (var agentId in agentIds)
        {
            await sessions.TerminateAsync(agentId, "revoked", closeStream: true, cancellationToken);
        }

        await audit.WriteAsync(
            "gateway.deployment.deregistered",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new { kind = GatewayKinds.External }),
            actor.IpAddress,
            cancellationToken);
    }

    private async Task<List<Guid>> RevokeAgentsForOfflineAsync(
        Guid deploymentId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var agents = await db.GatewayAgents
            .Where(x => x.DeploymentId == deploymentId && x.Status != GatewayAgentStatuses.Revoked)
            .ToListAsync(cancellationToken);

        foreach (var agent in agents)
        {
            agent.Status = GatewayAgentStatuses.Revoked;
            agent.RevokedAt = now;
            agent.UpdatedAt = now;
        }

        var agentIds = agents.Select(x => x.Id).ToList();

        if (agentIds.Count > 0)
        {
            var commands = await db.GatewayAgentCommands
                .Where(x => agentIds.Contains(x.AgentId)
                            && (x.Status == AgentCommandStatuses.Queued
                                || x.Status == AgentCommandStatuses.Claimed))
                .ToListAsync(cancellationToken);

            foreach (var command in commands)
            {
                command.Status = AgentCommandStatuses.Canceled;
                command.FinishedAt = now;
            }
        }

        var tokens = await db.GatewayAgentEnrollmentTokens
            .Where(x => x.DeploymentId == deploymentId && x.UsedAt == null)
            .ToListAsync(cancellationToken);
        db.GatewayAgentEnrollmentTokens.RemoveRange(tokens);

        var bindings = await db.GatewayCertificateBindings
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);
        db.GatewayCertificateBindings.RemoveRange(bindings);

        return agentIds;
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
}
