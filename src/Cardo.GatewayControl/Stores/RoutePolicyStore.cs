using Cardo.Data;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Stores;

/// <summary>gateway.route_policies 的读写。写入方是网关控制面，读取方是 IdentityEdge。</summary>
public sealed class RoutePolicyStore(CardoDbContext db)
{
    public async Task<IReadOnlyList<GatewayRoutePolicy>> ListAsync(CancellationToken cancellationToken)
        => await db.GatewayRoutePolicies
            .AsNoTracking()
            .OrderBy(x => x.RouteId)
            .ToListAsync(cancellationToken);

    public Task<GatewayRoutePolicy?> FindAsync(string routeId, CancellationToken cancellationToken)
        => db.GatewayRoutePolicies
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.RouteId == routeId, cancellationToken);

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
        else
        {
            existing.Protection = policy.Protection;
            existing.ResourceIdentifier = policy.ResourceIdentifier;
            existing.RequiredScopes = policy.RequiredScopes;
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
            .FirstOrDefaultAsync(x => x.RouteId == routeId, cancellationToken);

        if (existing is null)
        {
            return false;
        }

        db.GatewayRoutePolicies.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
