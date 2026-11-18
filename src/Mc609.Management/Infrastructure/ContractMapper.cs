using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Stores;
using Mc609.Management.Contracts;

namespace Mc609.Management.Infrastructure;

/// <summary>IdP 内部模型到 HTTP 契约的映射，避免各端点各写一份。</summary>
public static class ContractMapper
{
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

    public static RoleResponse ToResponse(RoleInfo role)
        => new(
            role.Id,
            role.Name,
            role.Description,
            role.IsBuiltin,
            role.Permissions,
            role.UserCount,
            role.GroupCount,
            role.CreatedAt);

    public static PermissionResponse ToResponse(PermissionInfo permission)
        => new(permission.Value, permission.Group, permission.DisplayName, permission.Description);

    public static ClientSummaryResponse ToResponse(ClientSummary client)
        => new(
            client.Id,
            client.ClientId,
            client.DisplayName,
            client.Type,
            client.Enabled,
            client.ConsentMode,
            client.AllowOfflineAccess,
            client.GrantTypes,
            client.CreatedAt,
            client.UpdatedAt);

    public static ClientDetailResponse ToResponse(ClientDetail client)
        => new(
            ToResponse(client.Summary),
            client.Description,
            client.RedirectUris,
            client.PostLogoutRedirectUris,
            client.Secrets.Select(ToResponse).ToList(),
            client.AllowedResources
                .Select(x => new ClientResourceRef(x.Id, x.Identifier, x.DisplayName, x.Enabled))
                .ToList(),
            client.AllowedScopes
                .Select(x => new ClientScopeRef(
                    x.Id,
                    x.Name,
                    x.DisplayName,
                    x.Description,
                    x.ResourceId,
                    x.ResourceIdentifier,
                    x.ResourceDisplayName,
                    x.IsBuiltin))
                .ToList(),
            client.AccessTokenLifetimeSeconds,
            client.IdTokenLifetimeSeconds,
            client.RefreshTokenLifetimeDays,
            client.Warnings);

    private static ClientSecretResponse ToResponse(ClientSecretInfo secret)
        => new(secret.Id, secret.Hint, secret.CreatedAt, secret.ExpiresAt, secret.RevokedAt);

    public static ResourceSummaryResponse ToResponse(ResourceSummary resource)
        => new(
            resource.Id,
            resource.Identifier,
            resource.DisplayName,
            resource.Enabled,
            resource.ScopeCount,
            resource.ClientCount,
            resource.CreatedAt,
            resource.UpdatedAt);

    public static ResourceDetailResponse ToResponse(ResourceDetail resource)
        => new(
            ToResponse(resource.Summary),
            resource.Description,
            resource.AccessTokenLifetimeSeconds,
            resource.IncludeEmailClaim,
            resource.IncludeGroupsClaim,
            resource.Scopes.Select(ToResponse).ToList());

    public static ScopeResponse ToResponse(ScopeInfo scope)
        => new(
            scope.Id,
            scope.Name,
            scope.DisplayName,
            scope.Description,
            scope.IsBuiltin,
            scope.ResourceId,
            scope.ClientCount,
            scope.CreatedAt);

    public static SigningKeyResponse ToResponse(SigningKeyInfo key)
        => new(
            key.Kid,
            key.Algorithm,
            key.Status,
            key.CreatedAt,
            key.ActivatedAt,
            key.RetireAt,
            key.RetiredAt);

    public static InvitationInfo ToResponse(InvitationResult result)
        => new(result.Url, result.ExpiresAt, result.EmailSent);

    public static GroupResponse ToResponse(GroupInfo group)
        => new(group.Id, group.Name, group.Description, group.MemberCount, group.CreatedAt);

    public static SessionResponse ToResponse(SessionRecord session, Guid? currentSid)
        => new(
            session.Sid,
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
            currentSid == session.Sid);

    public static PasskeyResponse ToResponse(Passkey passkey)
        => new(passkey.Id, passkey.Name, passkey.IsDiscoverable, passkey.CreatedAt, passkey.LastUsedAt);
}
