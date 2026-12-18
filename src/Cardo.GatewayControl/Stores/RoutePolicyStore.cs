using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Stores;

/// <summary>gateway.route_policies 的读写。Phase 2 起仅作编辑态读模型，不再供网关运行时查询。</summary>
public sealed class RoutePolicyStore(CardoDbContext db, IEnvironmentContext envContext)
{
    public async Task<IReadOnlyList<GatewayRoutePolicy>> ListAsync(CancellationToken cancellationToken)
        => await db.GatewayRoutePolicies
            .AsNoTracking()
            .Where(x => x.EnvironmentId == envContext.EnvironmentId)
            .OrderBy(x => x.RouteId)
            .ToListAsync(cancellationToken);

    public Task<GatewayRoutePolicy?> FindAsync(string routeId, CancellationToken cancellationToken)
        => db.GatewayRoutePolicies
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.RouteId == routeId && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken);

    public async Task<GatewayRoutePolicy> UpsertAsync(
        GatewayRoutePolicy policy,
        CancellationToken cancellationToken)
    {
        var existing = await db.GatewayRoutePolicies
            .FirstOrDefaultAsync(x => x.RouteId == policy.RouteId, cancellationToken);

        if (existing is null)
        {
            db.GatewayRoutePolicies.Add(policy);
        }
        else if (existing.EnvironmentId != policy.EnvironmentId)
        {
            throw BusinessErrorException.Conflict("route_policy_conflict", "该路由 ID 已被其他环境占用。");
        }
        else
        {
            existing.Protection = policy.Protection;
            existing.ResourceIdentifier = policy.ResourceIdentifier;
            existing.MethodScopes = policy.MethodScopes;
            existing.Enabled = policy.Enabled;
            existing.UpdatedAt = policy.UpdatedAt;
            policy = existing;
        }

        await db.SaveChangesAsync(cancellationToken);
        return policy;
    }

    public async Task<bool> DeleteAsync(string routeId, CancellationToken cancellationToken)
    {
        var existing = await db.GatewayRoutePolicies
            .FirstOrDefaultAsync(
                x => x.RouteId == routeId && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken);

        if (existing is null)
        {
            return false;
        }

        db.GatewayRoutePolicies.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
