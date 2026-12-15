using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAgentService
{
    public async Task<AgentHeartbeatResponse> HeartbeatAsync(
        GatewayAgent agent,
        AgentHeartbeatRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        agent.AgentVersion = Trim(request.AgentVersion, 50) ?? agent.AgentVersion;
        agent.Os = Trim(request.Os, 50) ?? agent.Os;
        agent.Arch = Trim(request.Arch, 50) ?? agent.Arch;
        agent.LastSeenAt = now;
        agent.UpdatedAt = now;

        if (agent.Status == GatewayAgentStatuses.Pending)
        {
            agent.Status = GatewayAgentStatuses.Active;
        }

        ApplyLastError(agent, null, request.LastError, null, now);

        if (request.Capabilities is { } capabilities)
        {
            var manifestJson = Truncate(capabilities.GetRawText(), 20000);
            agent.Capabilities = manifestJson;
            await ApplyRuntimeSnapshotAsync(agent, manifestJson, now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await EnsureReenrollFlagAsync(agent, now, cancellationToken);

        var pending = await db.GatewayAgentCommands.CountAsync(
            x => x.AgentId == agent.Id && x.Status == AgentCommandStatuses.Queued,
            cancellationToken);

        var profile = await db.GatewayStreamProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == agent.DeploymentId, cancellationToken);

        return new AgentHeartbeatResponse(now, pending, profile?.Revision);
    }

    private static string Truncate(string value, int max)
        => value.Length <= max ? value : value[..max];
}
