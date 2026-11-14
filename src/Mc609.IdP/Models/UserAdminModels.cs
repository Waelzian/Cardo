using Mc609.Data.Entities;

namespace Mc609.IdP.Models;

public sealed record UserSummary(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    string Status,
    bool IsPlatformAdmin,
    bool? MfaRequired,
    bool HasTotp,
    int PasskeyCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt);

public sealed record UserDetail(
    User User,
    IReadOnlyList<GroupInfo> Groups,
    bool HasTotp,
    int PasskeyCount,
    DateTimeOffset? InvitationExpiresAt,
    bool IsLocked);

public sealed record UserListResult(IReadOnlyList<UserSummary> Items, int Total);

public sealed record CreateUserInput(
    string UserName,
    string? Email,
    string? DisplayName,
    bool IsPlatformAdmin,
    bool? MfaRequired,
    IReadOnlyCollection<Guid> GroupIds,
    bool SendInvitation);

public sealed record UpdateUserInput(
    string DisplayName,
    string? Email,
    bool IsPlatformAdmin,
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
