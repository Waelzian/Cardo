namespace Cardo.Identity.Contracts;

public sealed record LoginRequest(string UserName, string Password);

/// <summary>
/// 登录结果。status 为 ok 时 User 有值；mfa_required / mfa_enrollment_required 时
/// 只有 ChallengeId，后续验证由 MFA 端点完成。
/// </summary>
public sealed record LoginResponse(
    string Status,
    Guid? ChallengeId,
    IReadOnlyList<string>? AllowedMethods,
    SessionUserView? User,
    IReadOnlyList<string>? RecoveryCodes = null);

public sealed record SessionUserView(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    bool IsPlatformAdmin,
    string Status,
    IReadOnlyList<string> MfaMethods,
    bool MfaRequired);

/// <summary>退出当前账号后的活动账号；为 null 表示浏览器已无活动会话。</summary>
public sealed record LogoutResponse(SessionUserView? ActiveUser);
