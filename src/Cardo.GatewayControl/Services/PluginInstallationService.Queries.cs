using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginInstallationService
{
    private async Task EnsureNoActiveOperationAsync(
        Guid deploymentId,
        string pluginName,
        CancellationToken cancellationToken)
    {
        var active = await db.GatewayPluginInstallations.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.PluginName == pluginName
                 && (x.Status == PluginInstallationStatuses.Pending
                     || x.Status == PluginInstallationStatuses.Running
                     || x.Status == PluginInstallationStatuses.RollingBack),
            cancellationToken);

        if (active)
        {
            throw BusinessErrorException.Conflict("plugin_installation_in_progress", "该插件有进行中的操作。");
        }
    }

    private async Task<GatewayPluginInstallation?> CurrentInstallationAsync(
        Guid deploymentId,
        string pluginName,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginInstallations
            .Where(x => x.DeploymentId == deploymentId
                        && x.PluginName == pluginName
                        && (x.Status == PluginInstallationStatuses.Installed
                            || x.Status == PluginInstallationStatuses.Removed))
            .OrderByDescending(x => x.FinishedAt ?? x.RequestedAt)
            .ToListAsync(cancellationToken);

        return rows.FirstOrDefault() is { Status: PluginInstallationStatuses.Installed } installed
            ? installed
            : null;
    }

    private async Task<int> CurrentInstalledCountAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginInstallations
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        return rows
            .Where(x => x.Status is PluginInstallationStatuses.Installed or PluginInstallationStatuses.Removed)
            .GroupBy(x => x.PluginName)
            .Count(g => g.OrderByDescending(x => x.FinishedAt ?? x.RequestedAt)
                .First().Status == PluginInstallationStatuses.Installed);
    }

    private async Task<GatewayDeployment> RequireEnabledAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);
        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.PluginInstall);

        if (!deployment.PluginInstallationsEnabled)
        {
            throw BusinessErrorException.Conflict(
                "plugin_installation_disabled",
                "该部署未开启插件安装；请先在部署设置中开启。");
        }

        return deployment;
    }

    private async Task<GatewayDeployment> LoadDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayDeployments
               .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

    private static JsonObject ParseManifest(string manifest)
    {
        try
        {
            return JsonNode.Parse(manifest) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }

    private async Task<IReadOnlyList<PluginInstallationResponse>> ToResponsesAsync(
        IReadOnlyList<GatewayPluginInstallation> rows,
        CancellationToken cancellationToken)
    {
        var ids = rows.Select(x => x.Id).ToList();
        var commands = await db.GatewayAgentCommands
            .Where(x => x.InstallationId != null && ids.Contains(x.InstallationId.Value))
            .ToListAsync(cancellationToken);
        var agentIds = commands.Select(x => x.AgentId).Distinct().ToList();
        var agentRows = await db.GatewayAgents
            .Where(x => agentIds.Contains(x.Id))
            .ToListAsync(cancellationToken);

        var deploymentIds = rows.Select(x => x.DeploymentId).Distinct().ToList();
        var instances = await db.GatewayInstances
            .AsNoTracking()
            .Where(x => deploymentIds.Contains(x.DeploymentId) && x.DeletedAt == null)
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var versions = await db.GatewayPluginPackVersions
            .AsNoTracking()
            .Where(x => rows.Select(y => y.VersionId).Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Version, cancellationToken);

        return rows.Select(row => new PluginInstallationResponse(
            row.Id,
            row.DeploymentId,
            row.PluginName,
            row.PackId,
            row.VersionId,
            row.VersionId is { } versionId ? versions.GetValueOrDefault(versionId) : null,
            row.PreviousVersionId,
            row.Operation,
            row.Status,
            row.RequestedAt,
            row.FinishedAt,
            row.Error,
            row.Note,
            commands
                .Where(x => x.InstallationId == row.Id)
                .Select(x =>
                {
                    var agent = agentRows.FirstOrDefault(a => a.Id == x.AgentId);
                    var instanceId = x.InstanceId ?? agent?.InstanceId;

                    return new PluginInstallationAgentStatus(
                        x.AgentId,
                        agent?.Name ?? "unknown",
                        x.Status,
                        x.Error,
                        instanceId,
                        instanceId is { } id ? instances.GetValueOrDefault(id) : null);
                })
                .ToList(),
            ParseSkipped(row.SkippedTargets))).ToList();
    }

    private static IReadOnlyList<PluginInstallationSkippedTarget> ParseSkipped(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<PluginInstallationSkippedTarget>>(
                       json,
                       new JsonSerializerOptions(JsonSerializerDefaults.Web))
                   ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
