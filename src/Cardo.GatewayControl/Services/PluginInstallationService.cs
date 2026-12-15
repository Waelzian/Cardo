using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>插件安装/升级/卸载/回滚/校验的编排：校验、建单、命令、状态聚合。</summary>
public sealed partial class PluginInstallationService(
    CardoDbContext db,
    PluginPackReferenceService references,
    PluginCatalogService catalog,
    PluginInstallationTargetPlanner targetPlanner,
    GatewayAgentSessionHub sessions,
    DeploymentCredentialStore credentials,
    Apisix.IGatewayAdminEndpointSelector adminEndpoints,
    AuditEventWriter audit,
    IOptions<PluginPackageOptions> packageOptions,
    IClock clock)
{
    public async Task<PluginInstallationSettingsResponse> GetSettingsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);
        var installed = await CurrentInstalledCountAsync(deploymentId, cancellationToken);
        return new PluginInstallationSettingsResponse(deployment.PluginInstallationsEnabled, installed);
    }

    public async Task<PluginInstallationSettingsResponse> UpdateSettingsAsync(
        Guid deploymentId,
        bool enabled,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);

        // 外部网关不允许通过 Cardo 安装插件；托管网关仍可在关闭状态下重新开启。
        if (deployment.Kind != GatewayKinds.Managed)
        {
            GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.PluginInstall);
        }

        if (deployment.PluginInstallationsEnabled != enabled)
        {
            deployment.PluginInstallationsEnabled = enabled;
            deployment.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                enabled
                    ? "gateway.plugin_installations.enabled"
                    : "gateway.plugin_installations.disabled",
                actor.Id,
                actor.Name,
                "gateway_deployment",
                deployment.Id.ToString(),
                null,
                actor.IpAddress,
                cancellationToken);
        }

        return new PluginInstallationSettingsResponse(
            deployment.PluginInstallationsEnabled,
            await CurrentInstalledCountAsync(deploymentId, cancellationToken));
    }

    public async Task<PluginInstallationListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var rows = await db.GatewayPluginInstallations
            .Where(x => x.DeploymentId == deploymentId)
            .OrderByDescending(x => x.RequestedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        return new PluginInstallationListResponse(
            deploymentId,
            await ToResponsesAsync(rows, cancellationToken));
    }

    public async Task<IReadOnlyList<PluginInstallationStepResponse>> GetStepsAsync(
        Guid installationId,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayPluginInstallations.AnyAsync(
            x => x.Id == installationId,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("插件安装记录");
        }

        var steps = await db.GatewayPluginInstallationSteps
            .Where(x => x.InstallationId == installationId)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return steps.Select(x => new PluginInstallationStepResponse(
            x.Id,
            x.AgentId,
            x.InstanceId,
            x.CommandId,
            x.Stage,
            x.Status,
            x.StartedAt,
            x.FinishedAt,
            x.Detail,
            x.Error)).ToList();
    }

    public async Task SyncDriftAsync(
        GatewayAgent agent,
        JsonElement? managedPlugins,
        JsonElement? streamProxy,
        CancellationToken cancellationToken)
    {
        _ = agent;
        _ = managedPlugins;
        _ = streamProxy;
        await Task.CompletedTask;
    }
}
