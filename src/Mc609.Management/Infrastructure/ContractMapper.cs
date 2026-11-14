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
            detail.User.IsPlatformAdmin,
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
            currentSid == session.Sid);

    public static PasskeyResponse ToResponse(Passkey passkey)
        => new(passkey.Id, passkey.Name, passkey.IsDiscoverable, passkey.CreatedAt, passkey.LastUsedAt);
}
