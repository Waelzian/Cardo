using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>注册信息修改与类型切换；能力位由 <see cref="GatewayCapabilityPolicy"/> 实时计算。</summary>
public sealed class GatewayRegistryService(
    CardoDbContext db,
    DeploymentService deployments,
    ClusterLeaseStore leases,
    GatewayAgentSessionHub sessions,
    IOptions<CardoAuthOptions> cardoAuthOptions,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<DeploymentSummary> UpdateAsync(
        Guid id,
        UpdateGatewayRegistryRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(id, cancellationToken);
        var kind = GatewayRegistryRules.RequireKind(request.Kind);
        var changingKind = !string.Equals(kind, deployment.Kind, StringComparison.Ordinal);

        if (changingKind)
        {
            await EnsureKindChangeAllowedAsync(deployment, cancellationToken);
        }

        var cardoAuthVersion = request.CardoAuthVersion is null
            ? deployment.CardoAuthVersion
            : GatewayRegistryRules.NormalizeCardoAuthVersion(request.CardoAuthVersion);

        if (kind == GatewayKinds.Managed && string.IsNullOrWhiteSpace(cardoAuthVersion))
        {
            cardoAuthVersion = cardoAuthOptions.Value.PluginVersion;
        }

        var before = new
        {
            kind = deployment.Kind,
            certificate_push = deployment.CertificatePushEnabled,
            cardo_auth_version = deployment.CardoAuthVersion,
        };

        RowVersion.Apply(db, deployment, request.Version);
        deployment.Kind = kind;
        deployment.CertificatePushEnabled =
            request.CertificatePushEnabled ?? deployment.CertificatePushEnabled;
        deployment.CardoAuthVersion = cardoAuthVersion;
        deployment.UpdatedAt = clock.UtcNow;

        if (changingKind && kind == GatewayKinds.External)
        {
            // 外部网关不再接受 Cardo 代装插件；在途命令取消，代理吊销但保留历史。
            deployment.PluginInstallationsEnabled = false;

            var agents = await db.GatewayAgents
                .Where(x => x.DeploymentId == deployment.Id && x.Status != GatewayAgentStatuses.Revoked)
                .ToListAsync(cancellationToken);

            var now = clock.UtcNow;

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
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }

        if (changingKind && kind == GatewayKinds.External)
        {
            var revokedIds = await db.GatewayAgents
                .Where(x => x.DeploymentId == deployment.Id && x.Status == GatewayAgentStatuses.Revoked)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            foreach (var agentId in revokedIds)
            {
                await sessions.TerminateAsync(agentId, "revoked", closeStream: true, cancellationToken);
            }
        }

        await audit.WriteAsync(
            "gateway.registry.updated",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                kind_before = before.kind,
                kind_after = deployment.Kind,
                certificate_push_before = before.certificate_push,
                certificate_push_after = deployment.CertificatePushEnabled,
                cardo_auth_version_before = before.cardo_auth_version,
                cardo_auth_version_after = deployment.CardoAuthVersion,
            }),
            actor.IpAddress,
            cancellationToken);

        return (await deployments.GetAsync(id, cancellationToken)).Summary;
    }

    private async Task EnsureKindChangeAllowedAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == deployment.Id
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "registry_change_blocked",
                "该网关有进行中的发布，不能切换类型。");
        }

        if (await db.GatewayPluginInstallations.AnyAsync(
                x => x.DeploymentId == deployment.Id
                     && (x.Status == PluginInstallationStatuses.Pending
                         || x.Status == PluginInstallationStatuses.Running
                         || x.Status == PluginInstallationStatuses.RollingBack),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "registry_change_blocked",
                "该网关有进行中的插件安装，不能切换类型。");
        }

        if (await leases.IsHeldAsync(deployment.Id, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "registry_change_blocked",
                "该网关正在被发布或收敛任务占用，不能切换类型。");
        }
    }
}
