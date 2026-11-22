using Cardo.Data;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>业务资源目录的只读实现，供网关控制面校验资源绑定与 Scope 归属。</summary>
public sealed class ResourceCatalog(CardoDbContext db) : IResourceCatalog
{
    public async Task<IReadOnlyList<CatalogResource>> ListAsync(CancellationToken cancellationToken)
    {
        var resources = await db.OidcResources
            .AsNoTracking()
            .Include(x => x.Scopes)
            .OrderBy(x => x.Identifier)
            .ToListAsync(cancellationToken);

        return resources.Select(ToCatalog).ToList();
    }

    public async Task<CatalogResource?> FindAsync(string identifier, CancellationToken cancellationToken)
    {
        var resource = await db.OidcResources
            .AsNoTracking()
            .Include(x => x.Scopes)
            .FirstOrDefaultAsync(x => x.Identifier == identifier, cancellationToken);

        return resource is null ? null : ToCatalog(resource);
    }

    private static CatalogResource ToCatalog(Cardo.Data.Entities.OidcResource resource)
        => new(
            resource.Identifier,
            resource.DisplayName,
            resource.Enabled,
            resource.Scopes
                .Select(x => x.Name)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList());
}
