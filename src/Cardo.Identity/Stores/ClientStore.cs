using Cardo.Data;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Stores;

/// <summary>
/// 协议运行时读取客户端配置。写操作只走管理面；
/// 认证热路径经由 <see cref="ClientAuthCache"/> 命中进程内元数据缓存。
/// </summary>
public sealed class ClientStore(IdpDbContext db, ClientAuthCache cache)
{
    public Task<OidcClient?> FindByClientIdAsync(string clientId, CancellationToken cancellationToken)
        => cache.GetOrLoadAsync(
            clientId,
            ct => Query().FirstOrDefaultAsync(x => x.ClientId == clientId, ct),
            cancellationToken);

    public Task<OidcClient?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
        => Query().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    private IQueryable<OidcClient> Query()
        => db.OidcClients
            .AsNoTracking()
            .AsSplitQuery()
            .Include(x => x.RedirectUris)
            .Include(x => x.Secrets)
            .Include(x => x.AllowedResources).ThenInclude(x => x.Resource)
            .Include(x => x.AllowedScopes).ThenInclude(x => x.Scope).ThenInclude(x => x!.Resource);
}
