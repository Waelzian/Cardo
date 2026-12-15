using System.Text.Json;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

public sealed record StepUpMethods(bool Password, bool Totp, bool Passkey, bool Recovery);

public sealed record StepUpResult(DateTimeOffset ElevatedAt, string Method, int WindowSeconds);

/// <summary>
/// 敏感操作的再认证。只验证操作者本人的因子，成功后记录 elevated_at / elevated_method；
/// 不轮换 sid、不撤销令牌、不改变 auth_time。
/// </summary>
public sealed class StepUpService(
    UserService users,
    TotpService totp,
    PasskeyService passkeys,
    RecoveryCodeService recoveryCodes,
    MfaAttemptService attempts,
    SessionStore sessions,
    IdpSettingsStore settingsStore,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public async Task<StepUpMethods> GetMethodsAsync(User user, CancellationToken cancellationToken)
    {
        var security = (await settingsStore.GetAsync(cancellationToken)).Security;

        return new StepUpMethods(
            Password: await users.HasPasswordAsync(user.Id, cancellationToken),
            Totp: security.Mfa.TotpEnabled && await users.HasTotpAsync(user.Id, cancellationToken),
            Passkey: security.Mfa.PasskeyEnabled
                     && security.Mfa.PasskeySatisfiesMfa
                     && await users.HasMfaEligiblePasskeyAsync(user.Id, cancellationToken),
            Recovery: await recoveryCodes.HasAvailableAsync(user.Id, cancellationToken));
    }

    public async Task<StepUpResult> VerifyPasswordAsync(
        SessionRecord session,
        User user,
        string password,
        string? ip,
        CancellationToken cancellationToken)
    {
        var security = (await settingsStore.GetAsync(cancellationToken)).Security;

        if (user.LockedUntil is { } lockedUntil && lockedUntil > clock.UtcNow)
        {
            await WriteFailureAsync(user, session, StepUpMethodValues.Password, "account_locked", ip, cancellationToken);
            throw BusinessErrorException.Forbidden(
                "account_locked",
                "登录失败次数过多，请稍后再试。",
                new Dictionary<string, object?> { ["lockedUntil"] = lockedUntil });
        }

        if (string.IsNullOrEmpty(password) || password.Length > CardoLimits.PasswordMaxLength)
        {
            await WriteFailureAsync(user, session, StepUpMethodValues.Password, "invalid_credentials", ip, cancellationToken);
            throw BusinessErrorException.Invalid("invalid_credentials", "当前密码不正确。");
        }

        var result = await users.VerifyPasswordAsync(user, password, cancellationToken);
        if (result == PasswordVerificationResult.Failed)
        {
            // step-up 密码失败纳入账号级登录失败限制，与登录入口共享阈值。
            var lockout = await users.RegisterFailedAttemptAsync(user, security.Lockout, cancellationToken);
            var isLocked = lockout.LockedUntil is { } until && until > clock.UtcNow;

            await WriteFailureAsync(
                user,
                session,
                StepUpMethodValues.Password,
                isLocked ? "account_locked" : "invalid_credentials",
                ip,
                cancellationToken);

            if (isLocked)
            {
                throw BusinessErrorException.Forbidden(
                    "account_locked",
                    "密码验证失败次数过多，请稍后再试。",
                    new Dictionary<string, object?> { ["lockedUntil"] = lockout.LockedUntil });
            }

            throw BusinessErrorException.Invalid("invalid_credentials", "当前密码不正确。");
        }

        await users.ResetFailedAttemptsAsync(user, cancellationToken);
        return await CompleteAsync(user, session, StepUpMethodValues.Password, ip, cancellationToken);
    }

    public async Task<StepUpResult> VerifyTotpAsync(
        SessionRecord session,
        User user,
        string code,
        string? ip,
        CancellationToken cancellationToken)
    {
        await attempts.EnsureNotLockedAsync(user, ip, cancellationToken);

        var security = (await settingsStore.GetAsync(cancellationToken)).Security;
        if (!security.Mfa.TotpEnabled)
        {
            await WriteFailureAsync(user, session, StepUpMethodValues.Totp, "totp_disabled", ip, cancellationToken);
            throw BusinessErrorException.Invalid("totp_disabled", "平台未启用 TOTP。");
        }

        var credential = await users.FindTotpCredentialAsync(user.Id, cancellationToken);
        if (credential is null)
        {
            await WriteFailureAsync(user, session, StepUpMethodValues.Totp, "totp_not_bound", ip, cancellationToken);
            throw BusinessErrorException.Invalid("totp_not_bound", "该账号未绑定 TOTP。");
        }

        if (!await totp.VerifyAsync(credential, code, cancellationToken))
        {
            await FailMfaAsync(user, session, StepUpMethodValues.Totp, "invalid_code", ip, cancellationToken);
            throw BusinessErrorException.Invalid("invalid_code", "验证码不正确。");
        }

        return await CompleteAsync(user, session, StepUpMethodValues.Totp, ip, cancellationToken);
    }

    public async Task<StepUpResult> VerifyRecoveryAsync(
        SessionRecord session,
        User user,
        string code,
        string? ip,
        CancellationToken cancellationToken)
    {
        await attempts.EnsureNotLockedAsync(user, ip, cancellationToken);

        if (!await recoveryCodes.VerifyAndConsumeAsync(user, code, ip, cancellationToken))
        {
            await FailMfaAsync(user, session, StepUpMethodValues.Recovery, "invalid_code", ip, cancellationToken);
            throw BusinessErrorException.Invalid("invalid_code", "恢复码不正确。");
        }

        return await CompleteAsync(user, session, StepUpMethodValues.Recovery, ip, cancellationToken);
    }

    public async Task<StepUpResult> VerifyPasskeyAsync(
        SessionRecord session,
        User user,
        string ceremonyId,
        JsonElement assertion,
        string? ip,
        CancellationToken cancellationToken)
    {
        await attempts.EnsureNotLockedAsync(user, ip, cancellationToken);

        try
        {
            await passkeys.CompleteStepUpAsync(user, ceremonyId, assertion, cancellationToken);
        }
        catch (BusinessErrorException ex)
        {
            if (ex.Code is "passkey_rejected" or "passkey_not_found")
            {
                await FailMfaAsync(user, session, StepUpMethodValues.Passkey, ex.Code, ip, cancellationToken);
            }
            else
            {
                await WriteFailureAsync(user, session, StepUpMethodValues.Passkey, ex.Code, ip, cancellationToken);
            }

            throw;
        }

        return await CompleteAsync(user, session, StepUpMethodValues.Passkey, ip, cancellationToken);
    }

    /// <summary>
    /// 绑定新验证器时提交的验证码已经证明持有新因子，绑定成功后直接按 otp 提升会话；
    /// 触发绑定的敏感操作随即可以通过，不再要求第二次输入验证码。
    /// </summary>
    public Task<StepUpResult> CompleteEnrollmentAsync(
        SessionRecord session,
        User user,
        string? ip,
        CancellationToken cancellationToken)
        => CompleteAsync(user, session, StepUpMethodValues.Totp, ip, cancellationToken);

    private async Task<StepUpResult> CompleteAsync(
        User user,
        SessionRecord session,
        string method,
        string? ip,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (!await sessions.SetElevatedAsync(session.Sid, now, method, cancellationToken))
        {
            throw BusinessErrorException.Invalid("session_invalid", "会话已失效，请重新登录。");
        }

        await attempts.ResetAsync(user, cancellationToken);

        var window = (await settingsStore.GetAsync(cancellationToken)).Security.Session.StepUpWindow;

        await audit.WriteAsync(
            "auth.step_up.succeeded",
            user.Id,
            user.UserName,
            "session",
            session.Handle.ToString(),
            JsonSerializer.Serialize(new { method, handle = session.Handle }),
            ip,
            cancellationToken);

        return new StepUpResult(now, method, (int)Math.Round(window.TotalSeconds));
    }

    /// <summary>MFA 因子失败同时累加账号级计数；达到阈值后返回 403 mfa_locked。</summary>
    private async Task FailMfaAsync(
        User user,
        SessionRecord session,
        string method,
        string reason,
        string? ip,
        CancellationToken cancellationToken)
    {
        var locked = await attempts.RegisterFailureAsync(user, method, ip, cancellationToken);
        await WriteFailureAsync(user, session, method, reason, ip, cancellationToken);

        if (locked)
        {
            throw BusinessErrorException.Forbidden(
                "mfa_locked",
                "多因素认证失败次数过多，请稍后再试。",
                new Dictionary<string, object?> { ["lockedUntil"] = user.MfaLockedUntil });
        }
    }

    private Task WriteFailureAsync(
        User user,
        SessionRecord session,
        string method,
        string reason,
        string? ip,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            "auth.step_up.failed",
            user.Id,
            user.UserName,
            "session",
            session.Handle.ToString(),
            JsonSerializer.Serialize(new { method, handle = session.Handle, reason }),
            ip,
            cancellationToken);

    /// <summary>账户 API 入参使用 pwd / otp / fido / recovery，与身份声明保持一致。</summary>
    private static class StepUpMethodValues
    {
        public const string Password = AuthenticationMethodReferences.Password;

        public const string Totp = AuthenticationMethodReferences.Totp;

        public const string Passkey = AuthenticationMethodReferences.Passkey;

        public const string Recovery = AuthenticationMethodReferences.Recovery;
    }
}
