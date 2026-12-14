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
    MfaLocked,
    MfaUnavailable,
}

/// <summary>登录流程的各阶段结果，端点据此决定响应与是否写 Cookie。</summary>
public sealed record LoginOutcome(
    LoginStatus Status,
    User? User = null,
    Guid? ChallengeId = null,
    string? SessionId = null,
    DateTimeOffset? SessionExpiresAt = null,
    IReadOnlyList<string>? AllowedMethods = null,
    string? ChallengeToken = null,
    IReadOnlyList<string>? RecoveryCodes = null)
{
    public static LoginOutcome Success(
        User user,
        string sessionId,
        DateTimeOffset expiresAt,
        IReadOnlyList<string>? recoveryCodes = null)
        => new(
            LoginStatus.Success,
            user,
            SessionId: sessionId,
            SessionExpiresAt: expiresAt,
            RecoveryCodes: recoveryCodes);

    public static LoginOutcome Mfa(
        User user,
        Guid challengeId,
        string challengeToken,
        IReadOnlyList<string> methods)
        => new(
            LoginStatus.MfaRequired,
            user,
            challengeId,
            AllowedMethods: methods,
            ChallengeToken: challengeToken);

    public static LoginOutcome Enrollment(
        User user,
        Guid challengeId,
        string challengeToken,
        IReadOnlyList<string> methods)
        => new(
            LoginStatus.MfaEnrollmentRequired,
            user,
            challengeId,
            AllowedMethods: methods,
            ChallengeToken: challengeToken);

    public static LoginOutcome Failure(LoginStatus status, User? user = null)
        => new(status, user);
}

public enum LoginChallengePurpose
{
    MfaVerify,
    MfaEnrollment,
}
