using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Cardo.ServerControl.Contracts;

namespace Cardo.ServerControl.Services;

/// <summary>全局概览中的服务器摘要：总数、在线数、离线数与待审批数。</summary>
public sealed class ServerOverviewProvider(
    CardoDbContext db,
    ServerAgentRuntimeStore runtime,
    IOptions<ServerOptions> options,
    IClock clock)
    : IServerOverviewProvider
{
    public async Task<ServerOverviewSummary> GetAsync(CancellationToken cancellationToken)
    {
        var ids = await db.Servers
            .AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var agents = await runtime.GetManyAsync(ids, cancellationToken);
        var offlineAfter = clock.UtcNow.AddSeconds(-options.Value.OfflineAfterSeconds);

        var online = ids.Count(id
            => agents.TryGetValue(id, out var agent)
               && agent.LastHeartbeatAt >= offlineAfter);

        var pendingApprovals = await db.ServerCommands
            .CountAsync(x => x.Status == ServerCommandStatuses.PendingApproval, cancellationToken);

        return new ServerOverviewSummary(
            ids.Count,
            online,
            ids.Count - online,
            PendingApprovals: pendingApprovals);
    }
}
