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

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginInstallationService
{
    public async Task<PluginInstallationResponse> RequestUninstallAsync(
        Guid deploymentId,
        PluginUninstallRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await RequireEnabledAsync(deploymentId, cancellationToken);
        _ = deployment;
        var pluginName = (request.PluginName ?? string.Empty).Trim();

        if (pluginName.Length == 0)
        {
            throw BusinessErrorException.Invalid("plugin_installation_not_found", "缺少插件名。");
        }

        var usedBy = await references.FindAsync(pluginName, cancellationToken);

        if (usedBy.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "plugin_in_use",
                $"插件仍被引用：{string.Join('、', usedBy)}。");
        }

        await EnsureNoActiveOperationAsync(deploymentId, pluginName, cancellationToken);
        var current = await CurrentInstallationAsync(deploymentId, pluginName, cancellationToken)
                      ?? throw BusinessErrorException.Conflict("plugin_not_installed", "该插件没有 Cardo 安装记录。");

        var targets = await targetPlanner.PlanAsync(
            deploymentId,
            null,
            GatewayRuntimeOperations.PluginRemove,
            cancellationToken);
        var now = clock.UtcNow;

        var installation = new GatewayPluginInstallation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            PluginName = pluginName,
            PackId = current.PackId,
            VersionId = current.VersionId,
            PreviousVersionId = current.VersionId,
            Operation = PluginInstallationOperations.Uninstall,
            Status = PluginInstallationStatuses.Running,
            RequestedBy = actor.Id,
            RequestedAt = now,
            Note = Trim(request.Note, 1000),
        };

        db.GatewayPluginInstallations.Add(installation);
        await targetPlanner.CreateCommandsAsync(
            installation,
            targets,
            AgentCommandKinds.PluginUninstall,
            new JsonObject
            {
                ["pluginName"] = pluginName,
                ["versionId"] = current.VersionId?.ToString(),
                ["positions"] = new JsonArray(PositionsOf(current.VersionId).Select(x => (JsonNode?)x).ToArray()),
            },
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        sessions.NotifyAgents(targets.Targets.Select(x => x.Agent.Id));
        await audit.WriteAsync(
            "gateway.plugin_installation.requested",
            actor.Id,
            actor.Name,
            "gateway_plugin_installation",
            installation.Id.ToString(),
            JsonSerializer.Serialize(new { plugin = pluginName, operation = "uninstall" }),
            actor.IpAddress,
            cancellationToken);

        return (await ToResponsesAsync([installation], cancellationToken))[0];
    }

    public async Task<PluginInstallationResponse> RequestRollbackAsync(
        Guid installationId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var source = await db.GatewayPluginInstallations
                         .FirstOrDefaultAsync(x => x.Id == installationId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("插件安装记录");

        if (source.Status is not (PluginInstallationStatuses.Installed or PluginInstallationStatuses.Failed))
        {
            throw BusinessErrorException.Conflict("plugin_installation_in_progress", "当前状态不能回滚。");
        }

        if (source.PreviousVersionId is null)
        {
            throw BusinessErrorException.Conflict("plugin_rollback_failed", "没有可回滚的历史版本。");
        }

        var deployment = await RequireEnabledAsync(source.DeploymentId, cancellationToken);
        _ = deployment;
        await EnsureNoActiveOperationAsync(source.DeploymentId, source.PluginName, cancellationToken);
        var targets = await targetPlanner.PlanAsync(
            source.DeploymentId,
            null,
            GatewayRuntimeOperations.PluginRemove,
            cancellationToken);
        var now = clock.UtcNow;

        var installation = new GatewayPluginInstallation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = source.DeploymentId,
            PluginName = source.PluginName,
            PackId = source.PackId,
            VersionId = source.PreviousVersionId,
            PreviousVersionId = source.VersionId,
            Operation = PluginInstallationOperations.Rollback,
            Status = PluginInstallationStatuses.Running,
            RequestedBy = actor.Id,
            RequestedAt = now,
        };

        db.GatewayPluginInstallations.Add(installation);
        await targetPlanner.CreateCommandsAsync(
            installation,
            targets,
            AgentCommandKinds.PluginRollback,
            new JsonObject
            {
                ["pluginName"] = source.PluginName,
                ["versionId"] = source.PreviousVersionId?.ToString(),
                ["positions"] = new JsonArray(PositionsOf(source.PreviousVersionId)
                    .Select(x => (JsonNode?)x).ToArray()),
            },
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        sessions.NotifyAgents(targets.Targets.Select(x => x.Agent.Id));
        await audit.WriteAsync(
            "gateway.plugin_installation.requested",
            actor.Id,
            actor.Name,
            "gateway_plugin_installation",
            installation.Id.ToString(),
            JsonSerializer.Serialize(new { plugin = source.PluginName, operation = "rollback" }),
            actor.IpAddress,
            cancellationToken);

        return (await ToResponsesAsync([installation], cancellationToken))[0];
    }

    public async Task<PluginInstallationResponse> RequestVerifyAsync(
        Guid installationId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var source = await db.GatewayPluginInstallations
                         .FirstOrDefaultAsync(x => x.Id == installationId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("插件安装记录");

        await RequireEnabledAsync(source.DeploymentId, cancellationToken);
        await EnsureNoActiveOperationAsync(source.DeploymentId, source.PluginName, cancellationToken);
        var targets = await targetPlanner.PlanAsync(
            source.DeploymentId,
            null,
            GatewayRuntimeOperations.PluginVerify,
            cancellationToken);
        var now = clock.UtcNow;

        var installation = new GatewayPluginInstallation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = source.DeploymentId,
            PluginName = source.PluginName,
            PackId = source.PackId,
            VersionId = source.VersionId,
            PreviousVersionId = source.PreviousVersionId,
            Operation = PluginInstallationOperations.Verify,
            Status = PluginInstallationStatuses.Running,
            RequestedBy = actor.Id,
            RequestedAt = now,
        };

        db.GatewayPluginInstallations.Add(installation);
        await targetPlanner.CreateCommandsAsync(
            installation,
            targets,
            AgentCommandKinds.PluginVerify,
            new JsonObject { ["pluginName"] = source.PluginName },
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        sessions.NotifyAgents(targets.Targets.Select(x => x.Agent.Id));
        return (await ToResponsesAsync([installation], cancellationToken))[0];
    }
}
