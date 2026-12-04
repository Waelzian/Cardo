using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>IdP 概览统计。只读取身份与 OIDC 的 schema；Control Plane 经内部 API 聚合。</summary>
public sealed class IdentityOverviewService(IdpDbContext db) : IIdentityOverviewProvider
{
    public async Task<IdentityOverviewSummary> GetAsync(CancellationToken cancellationToken)
        => new(
            true,
            await db.Users.CountAsync(cancellationToken),
            await db.Users.CountAsync(x => x.Status == UserStatuses.Active, cancellationToken),
            await db.UserGroups.CountAsync(cancellationToken),
            await db.OidcClients.CountAsync(cancellationToken),
            await db.OidcResources.CountAsync(cancellationToken));
}
