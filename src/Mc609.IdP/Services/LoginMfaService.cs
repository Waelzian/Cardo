using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Stores;
using Mc609.Platform;
using Mc609.Shared.Abstractions;

namespace Mc609.IdP.Services;

/// <summary>
/// 登录期间的 MFA 步骤：验证码校验与强制绑定，成功后统一由 LoginService 发会话。
/// </summary>
public sealed class LoginMfaService(
    LoginChallengeStore challenges,
    UserService users,
    TotpService totp,
    LoginService login,
    AuditLogWriter audit,
    IClock clock)
{
    public async Task<LoginOutcome> VerifyTotpAsync(
        Guid challengeId,
        string code,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var challenge = challenges.Get(challengeId)
                        ?? throw BusinessErrorException.Invalid("challenge_expired", "登录已超时，请重新登录。");

        if (challenge.Purpose != LoginChallengePurpose.MfaVerify)
        {
            throw BusinessErrorException.Invalid("challenge_invalid", "当前登录状态不允许该操作。");
        }

        if (!LoginChallengeStore.MatchesSource(challenge, ip))
        {
            throw BusinessErrorException.Invalid("challenge_invalid", "登录来源已变化，请重新登录。");
        }

        var user = await users.FindByIdAsync(challenge.UserId, cancellationToken)
                   ?? throw BusinessErrorException.Invalid("challenge_expired", "登录已超时，请重新登录。");

        if (user.Status != UserStatuses.Active)
        {
            challenges.Remove(challengeId);
            throw BusinessErrorException.Invalid("account_disabled", "账号当前不可用。");
        }

        var credential = await users.FindTotpCredentialAsync(user.Id, cancellationToken)
                         ?? throw BusinessErrorException.Invalid("challenge_invalid", "该账号未绑定 TOTP。");

        if (!await totp.VerifyAsync(credential, code, cancellationToken))
        {
            await audit.WriteAsync(
                "auth.mfa.failed",
                user.Id,
                user.UserName,
                "user",
                user.Id.ToString(),
                """{"method":"totp"}""",
                ip,
                cancellationToken);

            throw BusinessErrorException.Invalid("invalid_code", "验证码不正确。");
        }

        challenges.Remove(challengeId);

        var amr = challenge.Amr.Append(AuthenticationMethodReferences.Totp).ToList();
        return await login.CompleteAsync(user, challenge.AuthMethod, amr, ip, userAgent, cancellationToken);
    }

    /// <summary>登录时强制绑定：返回密钥与 otpauth 链接，用户扫码确认后完成登录。</summary>
    public async Task<TotpBeginResult> BeginEnrollmentAsync(Guid challengeId, CancellationToken cancellationToken)
    {
        var challenge = challenges.Get(challengeId)
                        ?? throw BusinessErrorException.Invalid("challenge_expired", "登录已超时，请重新登录。");

        if (challenge.Purpose != LoginChallengePurpose.MfaEnrollment)
        {
            throw BusinessErrorException.Invalid("challenge_invalid", "当前登录状态不允许该操作。");
        }

        var user = await users.FindByIdAsync(challenge.UserId, cancellationToken)
                   ?? throw BusinessErrorException.Invalid("challenge_expired", "登录已超时，请重新登录。");

        return await totp.BeginEnrollmentAsync(user, Scope(challengeId), cancellationToken);
    }

    public async Task<LoginOutcome> CompleteEnrollmentAsync(
        Guid challengeId,
        string code,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var challenge = challenges.Get(challengeId)
                        ?? throw BusinessErrorException.Invalid("challenge_expired", "登录已超时，请重新登录。");

        if (challenge.Purpose != LoginChallengePurpose.MfaEnrollment)
        {
            throw BusinessErrorException.Invalid("challenge_invalid", "当前登录状态不允许该操作。");
        }

        if (!LoginChallengeStore.MatchesSource(challenge, ip))
        {
            throw BusinessErrorException.Invalid("challenge_invalid", "登录来源已变化，请重新登录。");
        }

        var user = await users.FindByIdAsync(challenge.UserId, cancellationToken)
                   ?? throw BusinessErrorException.Invalid("challenge_expired", "登录已超时，请重新登录。");

        if (user.Status != UserStatuses.Active)
        {
            challenges.Remove(challengeId);
            throw BusinessErrorException.Invalid("account_disabled", "账号当前不可用。");
        }

        await totp.ConfirmEnrollmentAsync(user, Scope(challengeId), code, cancellationToken);
        challenges.Remove(challengeId);

        var amr = challenge.Amr.Append(AuthenticationMethodReferences.Totp).ToList();
        return await login.CompleteAsync(user, challenge.AuthMethod, amr, ip, userAgent, cancellationToken);
    }

    private static string Scope(Guid challengeId) => $"login:{challengeId:D}";
}
