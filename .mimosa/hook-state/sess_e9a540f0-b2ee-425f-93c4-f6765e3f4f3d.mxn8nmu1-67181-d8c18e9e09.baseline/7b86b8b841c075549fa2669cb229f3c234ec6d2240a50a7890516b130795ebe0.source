using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Models;
using Cardo.Identity.Stores;
using Cardo.Shared;

namespace Cardo.Identity.Endpoints;

/// <summary>账户与管理响应的集中映射，避免端点重复拼装。</summary>
internal static class AccountContractMapper
{
    public static SessionResponse ToResponse(
        SessionRecord session,
        Guid? currentSid,
        bool refreshable = false,
        DateTimeOffset? now = null)
        => new(
            session.Handle,
            session.Ip,
            session.Device,
            session.Browser,
            session.Os,
            session.AuthMethod,
            session.Amr,
            session.CreatedAt,
            session.LastSeenAt,
            session.ExpiresAt,
            session.AbsoluteExpiresAt,
            currentSid == session.Sid,
            (now ?? DateTimeOffset.UtcNow) < session.ExpiresAt,
            refreshable);

    public static PasskeyResponse ToResponse(Passkey passkey)
        => new(
            passkey.Id,
            passkey.Name,
            passkey.IsDiscoverable,
            passkey.MfaEligible,
            passkey.CreatedAt,
            passkey.LastUsedAt);

    public static AuthorizationClientResponse ToResponse(AccountAuthorizationSummary summary)
        => new(
            summary.ClientId,
            summary.ClientKey,
            summary.DisplayName,
            summary.ResourceId,
            summary.ResourceIdentifier,
            summary.ResourceDisplayName,
            summary.Preauthorized,
            summary.GrantedAt,
            summary.Scopes
                .Select(scope => new AuthorizedScopeResponse(
                    scope.Name,
                    scope.DisplayName,
                    scope.Source,
                    scope.Name == CardoScopes.OfflineAccess,
                    scope.Source == OidcConsentSources.User,
                    scope.GrantedAt))
                .ToList());

    public static UserSummaryResponse ToResponse(UserSummary summary, IReadOnlyList<string> groups)
        => new(
            summary.Id,
            summary.UserName,
            summary.DisplayName,
            summary.Email,
            summary.Status,
            summary.IsPlatformAdmin,
            summary.Roles.Select(ToResponse).ToList(),
            summary.MfaRequired,
            summary.HasTotp,
            summary.PasskeyCount,
            groups,
            summary.CreatedAt,
            summary.LastLoginAt);

    public static UserDetailResponse ToResponse(UserDetail detail)
        => new(
            detail.User.Id,
            detail.User.UserName,
            detail.User.DisplayName,
            detail.User.Email,
            detail.User.Status,
            detail.IsPlatformAdmin,
            detail.Roles.Select(ToResponse).ToList(),
            detail.User.MfaRequired,
            detail.HasTotp,
            detail.PasskeyCount,
            detail.Groups.Select(x => new GroupRef(x.Id, x.Name)).ToList(),
            detail.User.CreatedAt,
            detail.User.UpdatedAt,
            detail.User.LastLoginAt,
            detail.User.ActivatedAt,
            detail.User.EmailVerifiedAt,
            detail.IsLocked,
            detail.User.LockedUntil,
            detail.InvitationExpiresAt);

    public static RoleRefResponse ToResponse(RoleRef role)
        => new(role.Id, role.Name, role.IsBuiltin);
}
