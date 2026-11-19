using Mc609.Data;
using Mc609.Gateway.Models;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Gateway.Services;

/// <summary>
/// 网关侧引用查询：集群被哪些路由引用、资源/Scope 被哪些路由引用。
/// Management 在删除资源或 Scope 前调用，保持 IdP 不引用 Gateway。
/// </summary>
public sealed class GatewayReferenceService(Mc609DbContext db)
{
    public async Task<IReadOnlyList<GatewayRouteReference>> ListByClusterAsync(
        Guid clusterId,
        CancellationToken cancellationToken)
        => await QueryAsync(
            route => route.ClusterId == clusterId,
            cancellationToken);

    public async Task<IReadOnlyList<GatewayRouteReference>> ListByResourceAsync(
        string resourceIdentifier,
        CancellationToken cancellationToken)
        => await QueryAsync(
            route => route.ResourceIdentifier == resourceIdentifier,
            cancellationToken);

    public async Task<IReadOnlyList<GatewayRouteReference>> ListByScopeAsync(
        string scopeName,
        CancellationToken cancellationToken)
        => await QueryAsync(
            route => route.RequiredScopes.Contains(scopeName),
            cancellationToken);

    public Task<int> CountByClusterAsync(Guid clusterId, CancellationToken cancellationToken)
        => db.GatewayRoutes.CountAsync(route => route.ClusterId == clusterId, cancellationToken);

    public Task<bool> AnyByResourceAsync(string resourceIdentifier, CancellationToken cancellationToken)
        => db.GatewayRoutes.AnyAsync(
            route => route.ResourceIdentifier == resourceIdentifier,
            cancellationToken);

    public Task<bool> AnyByScopeAsync(string scopeName, CancellationToken cancellationToken)
        => db.GatewayRoutes.AnyAsync(
            route => route.RequiredScopes.Contains(scopeName),
            cancellationToken);

    private async Task<IReadOnlyList<GatewayRouteReference>> QueryAsync(
        System.Linq.Expressions.Expression<Func<Data.Entities.GatewayRoute, bool>> predicate,
        CancellationToken cancellationToken)
        => await db.GatewayRoutes
            .AsNoTracking()
            .Where(predicate)
            .OrderBy(route => route.Name)
            .Select(route => new GatewayRouteReference(
                route.Application!.Id,
                route.Application.Name,
                route.Application.DisplayName,
                route.Id,
                route.Name,
                route.DisplayName,
                route.Protection,
                route.ResourceIdentifier))
            .ToListAsync(cancellationToken);
}
