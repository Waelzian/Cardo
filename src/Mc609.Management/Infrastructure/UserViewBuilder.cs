using Mc609.Data.Entities;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Platform;

namespace Mc609.Management.Infrastructure;

/// <summary>把用户实体转换成前端需要的当前用户视图，集中 MFA 状态与权限计算。</summary>
public sealed class UserViewBuilder(
    UserService users,
    PlatformSettingsStore settingsStore,
    PermissionService permissions)
{
    public async Task<MeResponse> BuildAsync(User user, CancellationToken cancellationToken)
    {
        var security = (await settingsStore.GetAsync(cancellationToken)).Security;
        var permissionSnapshot = await permissions.GetAsync(user.Id, cancellationToken);

        var availability = MfaPolicy.CheckAvailability(
            await users.HasTotpAsync(user.Id, cancellationToken),
            await users.HasPasskeyAsync(user.Id, cancellationToken),
            security.Mfa);

        return new MeResponse(
            user.Id,
            user.UserName,
            user.DisplayName,
            user.Email,
            permissionSnapshot.IsPlatformAdmin,
            permissionSnapshot.Permissions,
            permissionSnapshot.Roles,
            user.Status,
            MfaPolicy.AllowedMethods(availability),
            MfaPolicy.IsRequired(user, security));
    }
}
