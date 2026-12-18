using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAgentService
{
    public static string SlotForKind(string kind) => kind switch
    {
        AgentCommandKinds.PluginInstall or AgentCommandKinds.PluginUninstall
            or AgentCommandKinds.PluginRollback or AgentCommandKinds.StreamApplyProfile => "install",
        AgentCommandKinds.PluginReload => "reload",
        _ => "observe",
    };

    private static readonly string[] AllCommandKinds =
    [
        AgentCommandKinds.PluginInstall,
        AgentCommandKinds.PluginUninstall,
        AgentCommandKinds.PluginRollback,
        AgentCommandKinds.PluginVerify,
        AgentCommandKinds.PluginReload,
        AgentCommandKinds.StreamApplyProfile,
        AgentCommandKinds.StreamVerify,
        AgentCommandKinds.Status,
    ];

    public async Task<AgentCommandEnvelope?> ClaimNextForSessionAsync(
        Guid agentId,
        IReadOnlyCollection<string> busySlots,
        CancellationToken cancellationToken)
    {
        var excludedKinds = AllCommandKinds
            .Where(kind => busySlots.Contains(SlotForKind(kind)))
            .ToList();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var agent = await db.GatewayAgents
            .Where(x => x.Id == agentId)
            .Select(x => new { x.Status, x.DeploymentId })
            .FirstOrDefaultAsync(cancellationToken);

        if (agent is null
            || agent.Status != GatewayAgentStatuses.Active
            || !await db.GatewayDeployments.AnyAsync(
                x => x.Id == agent.DeploymentId && x.DeletedAt == null,
                cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var query = db.GatewayAgentCommands
            .Where(x => x.AgentId == agentId && x.Status == AgentCommandStatuses.Queued);

        if (excludedKinds.Count > 0)
        {
            query = query.Where(x => !excludedKinds.Contains(x.Kind));
        }

        var candidateId = await query
            .OrderBy(x => x.CreatedAt)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (candidateId is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var command = await db.GatewayAgentCommands
            .FromSqlInterpolated($"""
                SELECT * FROM gateway.agent_commands
                WHERE id = {candidateId.Value} AND status = 'queued'
                FOR UPDATE SKIP LOCKED
                """)
            .FirstOrDefaultAsync(cancellationToken);

        if (command is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var now = clock.UtcNow;
        command.Status = AgentCommandStatuses.Claimed;
        command.ClaimedAt = now;
        command.LeaseUntil = now.AddSeconds(options.Value.CommandTimeoutSeconds);
        command.Attempts += 1;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToEnvelope(command);
    }

    public async Task<bool> AcceptCommandAsync(
        Guid agentId,
        Guid commandId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var command = await db.GatewayAgentCommands
            .FirstOrDefaultAsync(
                x => x.Id == commandId
                     && x.AgentId == agentId
                     && x.Status == AgentCommandStatuses.Claimed,
                cancellationToken);

        if (command is null)
        {
            return false;
        }

        command.LeaseUntil = now.AddSeconds(options.Value.CommandTimeoutSeconds);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> TouchCommandLeaseAsync(
        Guid agentId,
        Guid commandId,
        CancellationToken cancellationToken)
    {
        return await AcceptCommandAsync(agentId, commandId, cancellationToken);
    }

    public async Task ReleaseCommandsAsync(
        Guid agentId,
        IReadOnlyCollection<Guid> commandIds,
        CancellationToken cancellationToken)
    {
        if (commandIds.Count == 0)
        {
            return;
        }

        await db.GatewayAgentCommands
            .Where(x => x.AgentId == agentId
                        && commandIds.Contains(x.Id)
                        && x.Status == AgentCommandStatuses.Claimed)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, AgentCommandStatuses.Queued)
                    .SetProperty(x => x.LeaseUntil, (DateTimeOffset?)null)
                    .SetProperty(x => x.ClaimedAt, (DateTimeOffset?)null),
                cancellationToken);
    }
}
