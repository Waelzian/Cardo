using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginInstallationService
{
    public async Task HandleCommandResultAsync(
        GatewayAgentCommand command,
        CancellationToken cancellationToken)
    {
        if (command.InstallationId is not { } installationId)
        {
            return;
        }

        await PersistStepsAsync(command, cancellationToken);

        var installation = await db.GatewayPluginInstallations
            .FirstOrDefaultAsync(x => x.Id == installationId, cancellationToken);

        if (installation is null || installation.Status != PluginInstallationStatuses.Running)
        {
            return;
        }

        var commands = await db.GatewayAgentCommands
            .Where(x => x.InstallationId == installationId)
            .ToListAsync(cancellationToken);

        if (commands.Any(x => x.Status == AgentCommandStatuses.Failed
                              || x.Status == AgentCommandStatuses.TimedOut
                              || x.Status == AgentCommandStatuses.Canceled)
            && installation.Operation is PluginInstallationOperations.Install
                or PluginInstallationOperations.Rollback)
        {
            await CompensateAsync(installation, commands, cancellationToken);
        }
    }

    public async Task FinalizeAsync(
        GatewayPluginInstallation installation,
        CancellationToken cancellationToken)
    {
        var commands = await db.GatewayAgentCommands
            .Where(x => x.InstallationId == installation.Id)
            .ToListAsync(cancellationToken);

        if (commands.Count == 0 || commands.Any(x => !AgentCommandStatuses.IsTerminal(x.Status)))
        {
            return;
        }

        var anyFailed = commands.Any(x => x.Status != AgentCommandStatuses.Succeeded);
        var now = clock.UtcNow;

        if (anyFailed)
        {
            if (installation.Operation == PluginInstallationOperations.Install
                && commands.Any(x => x.Status == AgentCommandStatuses.Succeeded))
            {
                await CompensateAsync(installation, commands, cancellationToken);
                return;
            }

            installation.Status = PluginInstallationStatuses.Failed;
            installation.Error = "代理执行失败：" + string.Join(
                "；",
                commands.Where(x => x.Status != AgentCommandStatuses.Succeeded)
                    .Select(x => x.Error ?? x.Status));
            installation.FinishedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(installation, "gateway.plugin_installation.failed", cancellationToken);
            return;
        }

        bool loaded;
        try
        {
            loaded = await IsPluginLoadedAsync(installation, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            installation.Status = PluginInstallationStatuses.Failed;
            installation.Error = ex.Message.Length <= 2000 ? ex.Message : ex.Message[..2000];
            installation.FinishedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(installation, "gateway.plugin_installation.failed", cancellationToken);
            return;
        }

        if (installation.Operation == PluginInstallationOperations.Uninstall)
        {
            if (loaded)
            {
                installation.Status = PluginInstallationStatuses.Inconsistent;
                installation.Error = "APISIX 仍报告插件已装载；请检查配置与容器。";
            }
            else
            {
                installation.Status = PluginInstallationStatuses.Removed;
            }

            installation.FinishedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(
                installation,
                installation.Status == PluginInstallationStatuses.Removed
                    ? "gateway.plugin_installation.uninstalled"
                    : "gateway.plugin_installation.inconsistent",
                cancellationToken);
            return;
        }

        if (!loaded)
        {
            if (installation.Operation is PluginInstallationOperations.Install
                or PluginInstallationOperations.Rollback)
            {
                await CompensateAsync(installation, commands, cancellationToken, "安装后探测不到插件。");
                return;
            }

            installation.Status = PluginInstallationStatuses.Failed;
            installation.Error = "APISIX 未报告插件已装载。";
            installation.FinishedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(installation, "gateway.plugin_installation.failed", cancellationToken);
            return;
        }

        installation.Status = PluginInstallationStatuses.Installed;
        installation.FinishedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(installation, "gateway.plugin_installation.installed", cancellationToken);
    }

    private async Task CompensateAsync(
        GatewayPluginInstallation installation,
        IReadOnlyList<GatewayAgentCommand> commands,
        CancellationToken cancellationToken,
        string? reason = null)
    {
        var succeededTargets = commands
            .Where(x => x.Status == AgentCommandStatuses.Succeeded)
            .GroupBy(x => x.AgentId)
            .Select(group => new
            {
                AgentId = group.Key,
                InstanceId = group.Select(x => x.InstanceId).FirstOrDefault(),
            })
            .ToList();

        if (succeededTargets.Count == 0)
        {
            installation.Status = PluginInstallationStatuses.Failed;
            installation.Error = reason ?? "全部代理执行失败。";
            installation.FinishedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await AuditAsync(installation, "gateway.plugin_installation.failed", cancellationToken);
            return;
        }

        installation.Status = PluginInstallationStatuses.RollingBack;
        installation.Error = reason;

        foreach (var target in succeededTargets)
        {
            db.GatewayAgentCommands.Add(new GatewayAgentCommand
            {
                Id = Guid.CreateVersion7(),
                AgentId = target.AgentId,
                InstanceId = target.InstanceId,
                DeploymentId = installation.DeploymentId,
                InstallationId = installation.Id,
                Kind = AgentCommandKinds.PluginRollback,
                Payload = new JsonObject
                {
                    ["pluginName"] = installation.PluginName,
                    ["positions"] = new JsonArray(PositionsOf(installation.VersionId)
                        .Select(x => (JsonNode?)x).ToArray()),
                }.ToJsonString(),
                Status = AgentCommandStatuses.Queued,
                CreatedAt = clock.UtcNow,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(installation, "gateway.plugin_installation.compensating", cancellationToken);
    }

    private async Task AuditAsync(
        GatewayPluginInstallation installation,
        string action,
        CancellationToken cancellationToken)
        => await audit.WriteAsync(
            action,
            installation.RequestedBy,
            "gateway-installation",
            "gateway_plugin_installation",
            installation.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                plugin = installation.PluginName,
                operation = installation.Operation,
                status = installation.Status,
                error = installation.Error,
            }),
            null,
            cancellationToken);

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    private static string Truncate(string? value, int max)
        => value is null ? string.Empty : value.Length <= max ? value : value[..max];
}
