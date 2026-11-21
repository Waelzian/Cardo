using Cardo.Data;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>控制面板概览需要的身份统计。只读取身份与 OIDC 的 schema。</summary>
public sealed record IdentityOverview(
    int Users,
    int ActiveUsers,
    int Groups,
    int Clients,
    int Resources);

public sealed class IdentityOverviewService(CardoDbContext db)
{
    public async Task<IdentityOverview> GetAsync(CancellationToken cancellationToken)
        => new(
            await db.Users.CountAsync(cancellationToken),
            await db.Users.CountAsync(x => x.Status == UserStatuses.Active, cancellationToken),
            await db.UserGroups.CountAsync(cancellationToken),
            await db.OidcClients.CountAsync(cancellationToken),
            await db.OidcResources.CountAsync(cancellationToken));
}
