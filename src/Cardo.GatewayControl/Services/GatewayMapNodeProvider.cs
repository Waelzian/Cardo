using Cardo.Data;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>给实时大屏提供网关落点；只读控制面库，不暴露凭据或路由。</summary>
public sealed class GatewayMapNodeProvider(CardoDbContext db) : IGatewayMapNodeProvider
{
    public async Task<IReadOnlyList<GatewayMapNode>> GetAsync(CancellationToken cancellationToken)
    {
        var rows = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .OrderBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.EnvironmentId,
                x.Name,
                x.RegionLabel,
                x.Longitude,
                x.Latitude,
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(x => new GatewayMapNode(
                x.Id,
                x.EnvironmentId,
                x.Name,
                x.RegionLabel,
                x.Longitude,
                x.Latitude))
            .ToList();
    }
}
