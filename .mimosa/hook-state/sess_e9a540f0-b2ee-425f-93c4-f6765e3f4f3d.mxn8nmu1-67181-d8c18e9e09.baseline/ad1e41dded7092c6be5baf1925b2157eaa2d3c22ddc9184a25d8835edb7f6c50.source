using Cardo.Data.Entities;

namespace Cardo.Identity.Models;

public sealed record UserSummary(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    string Status,
    bool IsPlatformAdmin,
    IReadOnlyList<RoleRef> Roles,
    bool? MfaRequired,
    bool HasTotp,
    int PasskeyCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt);

public sealed record UserDetail(
    User User,
    IReadOnlyList<GroupInfo> Groups,
    IReadOnlyList<RoleRef> Roles,
    bool IsPlatformAdmin,
    bool HasTotp,
    int PasskeyCount,
    DateTimeOffset? InvitationExpiresAt,
    bool IsLocked);

public sealed record UserListResult(IReadOnlyList<UserSummary> Items, int Total);

public sealed record CreateUserInput(
    string UserName,
    string? Email,
    string? DisplayName,
    IReadOnlyCollection<Guid> RoleIds,
    bool? MfaRequired,
    IReadOnlyCollection<Guid> GroupIds,
    bool SendInvitation);

public sealed record UpdateUserInput(
    string DisplayName,
    string? Email,
    IReadOnlyCollection<Guid> RoleIds,
    bool? MfaRequired,
    IReadOnlyCollection<Guid> GroupIds);

public sealed record CreateUserResult(UserDetail Detail, InvitationResult Invitation);

public sealed record InvitationResult(string Url, DateTimeOffset ExpiresAt, bool EmailSent);

public sealed record InvitationPreview(
    Guid UserId,
    string UserName,
    string DisplayName,
    string? Email,
    DateTimeOffset ExpiresAt);
