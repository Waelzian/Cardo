using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Models;
using Cardo.Platform;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

/// <summary>登录挑战的读取、失败计数与完成清理，供验证与绑定两条流程共用。</summary>
public sealed class LoginChallengeSupport(
    LoginChallengeStore challenges,
    UserService users,
    MfaAttemptService attempts,
    IdpAuditEventWriter audit)
{
    public async Task<(LoginChallenge Challenge, User User)> LoadAsync(
        Guid challengeId,
        string? challengeToken,
        LoginChallengePurpose purpose,
        string? ip,
        CancellationToken cancellationToken)
    {
        var challenge = await challenges.FindAsync(challengeId, challengeToken, cancellationToken)
                        ?? throw BusinessErrorException.Invalid("challenge_expired", "登录已超时，请重新登录。");

        if (!LoginChallengeStore.IsPurpose(challenge, purpose))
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
            await challenges.RemoveAsync(challenge.Id, cancellationToken);
            throw BusinessErrorException.Invalid("account_disabled", "账号当前不可用。");
        }

        return (challenge, user);
    }

    /// <summary>失败时同时累加挑战次数与账号级 MFA 失败次数。</summary>
    public async Task FailAsync(
        LoginChallenge challenge,
        User user,
        string method,
        string errorCode,
        string message,
        string? ip,
        CancellationToken cancellationToken)
    {
        var locked = await attempts.RegisterFailureAsync(user, method, ip, cancellationToken);
        if (locked)
        {
            await challenges.RemoveAsync(challenge.Id, cancellationToken);
            throw BusinessErrorException.Forbidden(
                "mfa_locked",
                "多因素认证失败次数过多，请稍后再试。",
                new Dictionary<string, object?> { ["lockedUntil"] = user.MfaLockedUntil });
        }

        var remaining = await challenges.RegisterFailureAsync(challenge.Id, cancellationToken);
        if (remaining == 0)
        {
            throw BusinessErrorException.Invalid(
                "challenge_expired",
                "验证未通过，登录已失效，请重新登录。");
        }

        throw BusinessErrorException.Invalid(errorCode, message);
    }

    public async Task CompleteAsync(
        LoginChallenge challenge,
        User user,
        string factor,
        string? ip,
        CancellationToken cancellationToken)
    {
        await challenges.RemoveAsync(challenge.Id, cancellationToken);
        await attempts.ResetAsync(user, cancellationToken);

        await audit.WriteAsync(
            "auth.mfa.succeeded",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            $$"""{"method":"{{factor}}"}""",
            ip,
            cancellationToken);
    }
}
