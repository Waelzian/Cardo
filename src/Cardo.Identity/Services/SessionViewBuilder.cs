using Cardo.Data.Entities;
using Cardo.Identity.Contracts;

namespace Cardo.Identity.Services;

/// <summary>把用户与当前有效权限组装成会话视图，避免端点直接拼装权限快照。</summary>
public sealed class SessionViewBuilder(PermissionService permissions)
{
    public async Task<SessionUserView> BuildAsync(User user, CancellationToken cancellationToken)
    {
        var snapshot = await permissions.GetAsync(user.Id, cancellationToken);

        return new SessionUserView(
            user.Id,
            user.UserName,
            user.DisplayName,
            user.Email,
            snapshot.Roles,
            snapshot.Permissions,
            snapshot.IsPlatformAdmin);
    }
}
