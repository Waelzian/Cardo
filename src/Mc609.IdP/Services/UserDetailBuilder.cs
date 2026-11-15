using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Stores;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Services;

/// <summary>把用户实体组装成管理面详情，集中角色、组、MFA 与邀请状态。</summary>
public sealed class UserDetailBuilder(
    Mc609DbContext db,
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
            userRoles.Any(x => x.Name == Mc609.Shared.Mc609Roles.PlatformAdmin),
            hasTotp,
            passkeys,
            invitationExpiresAt,
            user.LockedUntil is { } locked && locked > clock.UtcNow);
    }
}
