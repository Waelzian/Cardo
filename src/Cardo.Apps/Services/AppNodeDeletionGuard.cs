using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

/// <summary>节点删除保护：仍有未结束的应用部署时拒绝删除。</summary>
public sealed class AppNodeDeletionGuard(CardoDbContext db) : INodeDeletionGuard
{
    public async Task EnsureCanDeleteAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var active = await db.AppDeployments
            .AsNoTracking()
            .AnyAsync(
                x => x.NodeId == serverId
                     && x.DeletedAt == null
                     && x.Status != AppDeploymentStatuses.Removed,
                cancellationToken);

        if (active)
        {
            throw BusinessErrorException.Conflict(
                "node_has_deployments",
                "节点仍有应用部署；请先删除或迁移这些部署。");
        }
    }
}
