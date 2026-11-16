using System.Security.Claims;
using Mc609.Data.Entities;
using Mc609.IdP.Services;

namespace Mc609.Management.Infrastructure;

/// <summary>账户端点的共用用户加载：只接受处于可用状态的本人账号。</summary>
public static class AccountUser
{
    public static async Task<User?> LoadActiveAsync(
        ClaimsPrincipal principal,
        UserService users,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return null;
        }

        var user = await users.FindByIdAsync(userId.Value, cancellationToken);
        return user is { Status: UserStatuses.Active } ? user : null;
    }
}
