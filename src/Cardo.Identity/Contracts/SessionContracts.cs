namespace Cardo.Identity.Contracts;

public sealed record LoginRequest(string UserName, string Password);

/// <summary>
/// 登录结果。status 为 ok 时 User 有值；mfa_required / mfa_enrollment_required 时
/// 只有 ChallengeId，后续验证在 M1 的 MFA 端点完成。
/// </summary>
public sealed record LoginResponse(
    string Status,
    Guid? ChallengeId,
    IReadOnlyList<string>? AllowedMethods,
    SessionUserView? User);

public sealed record SessionUserView(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    bool IsPlatformAdmin);

public sealed record LogoutResponse(string Status);
