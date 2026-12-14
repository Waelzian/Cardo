namespace Cardo.Identity.Contracts;

public sealed record RoleRefResponse(Guid Id, string Name, bool IsBuiltin);

public sealed record GroupRef(Guid Id, string Name);

public sealed record UserSummaryResponse(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    string Status,
    bool IsPlatformAdmin,
    IReadOnlyList<RoleRefResponse> Roles,
    bool? MfaRequired,
    bool HasTotp,
    int PasskeyCount,
    IReadOnlyList<string> Groups,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt);

public sealed record UserListResponse(
    IReadOnlyList<UserSummaryResponse> Items,
    int Total,
    int Page,
    int PageSize);

public sealed record UserDetailResponse(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    string Status,
    bool IsPlatformAdmin,
    IReadOnlyList<RoleRefResponse> Roles,
    bool? MfaRequired,
    bool HasTotp,
    int PasskeyCount,
    IReadOnlyList<GroupRef> Groups,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset? ActivatedAt,
    DateTimeOffset? EmailVerifiedAt,
    bool IsLocked,
    DateTimeOffset? LockedUntil,
    DateTimeOffset? InvitationExpiresAt);

public sealed record InvitationInfo(string Url, DateTimeOffset ExpiresAt, bool EmailSent);

public sealed record CreateUserRequest(
    string UserName,
    string? Email,
    string? DisplayName,
    Guid[]? RoleIds,
    bool? MfaRequired,
    Guid[]? GroupIds,
    bool SendInvitation);

public sealed record CreateUserResponse(UserDetailResponse User, InvitationInfo? Invitation);

public sealed record UpdateUserRequest(
    string DisplayName,
    string? Email,
    Guid[]? RoleIds,
    bool? MfaRequired,
    Guid[]? GroupIds);

public sealed record UpdateUserStatusRequest(string Status);

public sealed record SetUserGroupsRequest(Guid[] GroupIds);

public sealed record SetUserRolesRequest(Guid[] RoleIds);
