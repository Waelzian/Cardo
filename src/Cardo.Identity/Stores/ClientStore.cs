using Cardo.Data;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Stores;

/// <summary>协议运行时读取客户端配置。写操作只走管理面。</summary>
public sealed class ClientStore(CardoDbContext db)
{
    public Task<OidcClient?> FindByClientIdAsync(string clientId, CancellationToken cancellationToken)
        => Query().FirstOrDefaultAsync(x => x.ClientId == clientId, cancellationToken);

    public Task<OidcClient?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
        => Query().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    private IQueryable<OidcClient> Query()
        => db.OidcClients
            .AsNoTracking()
            .Include(x => x.RedirectUris)
            .Include(x => x.Secrets)
            .Include(x => x.AllowedResources).ThenInclude(x => x.Resource)
            .Include(x => x.AllowedScopes).ThenInclude(x => x.Scope).ThenInclude(x => x!.Resource);
}
