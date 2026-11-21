using Cardo.Data.Entities;

namespace Cardo.Identity.Models;

public enum LoginStatus
{
    Success,
    InvalidCredentials,
    LockedOut,
    AccountDisabled,
    AccountPending,
    EmailNotVerified,
    MfaRequired,
    MfaEnrollmentRequired,
    MfaUnavailable,
}

/// <summary>登录流程的各阶段结果，端点据此决定响应与是否写 Cookie。</summary>
public sealed record LoginOutcome(
    LoginStatus Status,
    User? User = null,
    Guid? ChallengeId = null,
    string? SessionId = null,
    DateTimeOffset? SessionExpiresAt = null,
    IReadOnlyList<string>? AllowedMethods = null)
{
    public static LoginOutcome Success(User user, string sessionId, DateTimeOffset expiresAt)
        => new(LoginStatus.Success, user, SessionId: sessionId, SessionExpiresAt: expiresAt);

    public static LoginOutcome Mfa(User user, Guid challengeId, IReadOnlyList<string> methods)
        => new(LoginStatus.MfaRequired, user, challengeId, AllowedMethods: methods);

    public static LoginOutcome Enrollment(User user, Guid challengeId)
        => new(LoginStatus.MfaEnrollmentRequired, user, challengeId);

    public static LoginOutcome Failure(LoginStatus status, User? user = null)
        => new(status, user);
}

public enum LoginChallengePurpose
{
    MfaVerify,
    MfaEnrollment,
}

/// <summary>登录中间态：密码已通过、MFA 未完成。有效期为创建后的绝对五分钟。</summary>
public sealed record LoginChallenge(
    Guid Id,
    Guid UserId,
    LoginChallengePurpose Purpose,
    string AuthMethod,
    IReadOnlyList<string> Amr,
    string? Ip,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt);
