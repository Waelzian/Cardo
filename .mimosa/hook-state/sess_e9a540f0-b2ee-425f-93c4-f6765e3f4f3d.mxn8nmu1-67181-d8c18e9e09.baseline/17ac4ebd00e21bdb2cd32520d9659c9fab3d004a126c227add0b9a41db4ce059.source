using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Contracts;
using Cardo.Platform;

namespace Cardo.Identity.Services;

/// <summary>把用户与当前有效权限组装成会话视图，避免端点直接拼装权限快照。</summary>
public sealed class SessionViewBuilder(
    PermissionService permissions,
    UserService users,
    IdpSettingsStore settingsStore)
{
    public async Task<SessionUserView> BuildAsync(User user, CancellationToken cancellationToken)
    {
        var snapshot = await permissions.GetAsync(user.Id, cancellationToken);
        var security = (await settingsStore.GetAsync(cancellationToken)).Security;

        var availability = MfaPolicy.CheckAvailability(
            await users.HasTotpAsync(user.Id, cancellationToken),
            await users.HasMfaEligiblePasskeyAsync(user.Id, cancellationToken),
            security.Mfa);

        return new SessionUserView(
            user.Id,
            user.UserName,
            user.DisplayName,
            user.Email,
            snapshot.Roles,
            snapshot.Permissions,
            snapshot.IsPlatformAdmin,
            user.Status,
            MfaPolicy.FactorMethods(availability),
            MfaPolicy.EffectiveRequired(user, security.Mfa, availability));
    }
}
