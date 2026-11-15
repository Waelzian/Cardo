namespace Mc609.Management.Contracts;

public sealed record LoginRequest(string UserName, string Password);

/// <summary>
/// status 取值：<c>ok</c>、<c>mfa_required</c>、<c>mfa_enrollment_required</c>。
/// 后两种情况下没有会话，后续调用携带 challengeId。
/// </summary>
public sealed record LoginResponse(
    string Status,
    Guid? ChallengeId,
    IReadOnlyList<string>? Methods,
    MeResponse? User);

public sealed record MeResponse(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    bool IsPlatformAdmin,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Roles,
    string Status,
    IReadOnlyList<string> MfaMethods,
    bool MfaRequired);
