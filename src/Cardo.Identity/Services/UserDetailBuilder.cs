using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>把用户实体组装成管理面详情，集中角色、组、MFA 与邀请状态。</summary>
public sealed class UserDetailBuilder(
    CardoDbContext db,
    UserService users,
    GroupService groups,
    RoleService roles,
    OneTimeTokenStore tokens,
    IClock clock)
{
    public async Task<UserDetail> BuildAsync(User user, CancellationToken cancellationToken)
    {
        var userGroups = await groups.ListForUserAsync(user.Id, cancellationToken);
        var userRoles = await roles.GetRolesForUserAsync(user.Id, cancellationToken);
        var hasTotp = await users.HasTotpAsync(user.Id, cancellationToken);
        var passkeys = await db.Passkeys.CountAsync(x => x.UserId == user.Id, cancellationToken);

        var invitationExpiresAt = user.Status == UserStatuses.Pending
            ? await tokens.GetPendingExpiryAsync(user.Id, OneTimeTokenKinds.Invite, cancellationToken)
            : null;

        return new UserDetail(
            user,
            userGroups,
            userRoles,
            userRoles.Any(x => x.Name == Cardo.Shared.CardoRoles.PlatformAdmin),
            hasTotp,
            passkeys,
            invitationExpiresAt,
            user.LockedUntil is { } locked && locked > clock.UtcNow);
    }
}
