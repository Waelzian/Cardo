using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

/// <summary>
/// 密码登录编排：凭据校验 → 账号状态 → 锁定判定 → MFA 判定 → 发会话。
/// 只处理密码路径；MFA 与 Passkey 的后续步骤在 LoginMfaService / PasskeyService 中完成。
/// </summary>
public sealed class LoginService(
    UserService users,
    Argon2PasswordHasher hasher,
    IdpSettingsStore settingsStore,
    SessionIssuer sessionIssuer,
    LoginChallengeStore challenges,
    RecoveryCodeService recoveryCodes,
    MfaAttemptService mfaAttempts,
    IdpAuditEventWriter audit,
    IClock clock)
{
    private static readonly string DummyHash =
        new Argon2PasswordHasher().Hash("cardo-timing-equalizer");

    public async Task<LoginOutcome> LoginAsync(
        string userName,
        string password,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var normalizedUserName = userName?.Trim() ?? string.Empty;

        // 超长输入不进入用户查询、Argon2 或审计写入；与普通认证失败返回同一结果。
        if (normalizedUserName.Length is < 1 or > CardoLimits.UserNameMaxLength
            || string.IsNullOrEmpty(password)
            || password.Length > CardoLimits.PasswordMaxLength)
        {
            return LoginOutcome.Failure(LoginStatus.InvalidCredentials);
        }

        var user = await users.FindByUserNameAsync(normalizedUserName, cancellationToken);

        if (user is null)
        {
            // 与存在账号的路径保持相近耗时，避免通过响应时间枚举账号。
            hasher.Verify(password, DummyHash);
            await AuditAsync("auth.login.failed", null, normalizedUserName, "unknown_user", ip, cancellationToken);
            return LoginOutcome.Failure(LoginStatus.InvalidCredentials);
        }

        var security = (await settingsStore.GetAsync(cancellationToken)).Security;

        if (user.LockedUntil is { } lockedUntil && lockedUntil > clock.UtcNow)
        {
            // 锁定期间仍做一次哈希校验，让响应时间与正常失败一致。
            hasher.Verify(password, DummyHash);
            await AuditAsync("auth.login.locked", user.Id, user.UserName, "locked", ip, cancellationToken);
            return LoginOutcome.Failure(LoginStatus.LockedOut, user);
        }

        var verification = await users.VerifyPasswordAsync(user, password, cancellationToken);

        if (verification == PasswordVerificationResult.Failed)
        {
            var lockout = await users.RegisterFailedAttemptAsync(user, security.Lockout, cancellationToken);
            var isLocked = lockout.LockedUntil is { } until && until > clock.UtcNow;

            await AuditAsync(
                "auth.login.failed",
                user.Id,
                user.UserName,
                isLocked ? "bad_password_locked" : "bad_password",
                ip,
                cancellationToken);

            return LoginOutcome.Failure(isLocked ? LoginStatus.LockedOut : LoginStatus.InvalidCredentials, user);
        }

        await users.ResetFailedAttemptsAsync(user, cancellationToken);

        if (user.Status == UserStatuses.Disabled)
        {
            await AuditAsync("auth.login.blocked", user.Id, user.UserName, "disabled", ip, cancellationToken);
            return LoginOutcome.Failure(LoginStatus.AccountDisabled, user);
        }

        if (user.Status == UserStatuses.Pending)
        {
            var status = user.EmailVerifiedAt is null && !string.IsNullOrWhiteSpace(user.Email)
                ? LoginStatus.EmailNotVerified
                : LoginStatus.AccountPending;

            await AuditAsync("auth.login.blocked", user.Id, user.UserName, "pending", ip, cancellationToken);
            return LoginOutcome.Failure(status, user);
        }

        return await IssueOrChallengeAsync(user, security, ip, userAgent, cancellationToken);
    }

    /// <summary>
    /// 密码已通过后的 MFA 判定与发会话。Passkey 登录路径在校验断言后复用这一段。
    /// </summary>
    public async Task<LoginOutcome> IssueOrChallengeAsync(
        User user,
        SecuritySettings security,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken,
        string authMethod = SessionAuthMethods.Password,
        IReadOnlyList<string>? amr = null,
        IReadOnlyList<string>? enrollmentRecoveryCodes = null)
    {
        amr ??= [AuthenticationMethodReferences.Password];

        var availability = MfaPolicy.CheckAvailability(
            await users.HasTotpAsync(user.Id, cancellationToken),
            await users.HasMfaEligiblePasskeyAsync(user.Id, cancellationToken),
            security.Mfa);

        var mfaRequired = MfaPolicy.EffectiveRequired(user, security.Mfa, availability);

        var passkeySatisfiedMfa = string.Equals(authMethod, SessionAuthMethods.Passkey, StringComparison.Ordinal)
                                  && availability.HasPasskey
                                  && availability.PasskeySatisfiesMfa;

        if (mfaRequired && passkeySatisfiedMfa)
        {
            // Passkey 断言已经满足本次多因素要求，不能再要求 TOTP。
            return await CompleteAsync(user, authMethod, amr, ip, userAgent, cancellationToken, enrollmentRecoveryCodes);
        }

        if (mfaRequired && MfaPolicy.Satisfies(availability))
        {
            try
            {
                await mfaAttempts.EnsureNotLockedAsync(user, ip, cancellationToken);
            }
            catch (BusinessErrorException ex) when (ex.Code == "mfa_locked")
            {
                return LoginOutcome.Failure(LoginStatus.MfaLocked, user);
            }

            var hasRecovery = await recoveryCodes.HasAvailableAsync(user.Id, cancellationToken);
            var ticket = await challenges.CreateAsync(
                user.Id,
                LoginChallengePurpose.MfaVerify,
                authMethod,
                amr,
                ip,
                cancellationToken);

            return LoginOutcome.Mfa(
                user,
                ticket.ChallengeId,
                ticket.CookieToken,
                MfaPolicy.VerifyMethods(availability, hasRecovery));
        }

        if (mfaRequired && MfaPolicy.CanSatisfyByEnrollment(security.Mfa))
        {
            var ticket = await challenges.CreateAsync(
                user.Id,
                LoginChallengePurpose.MfaEnrollment,
                authMethod,
                amr,
                ip,
                cancellationToken);

            var methods = new List<string>(2);
            if (security.Mfa.TotpEnabled)
            {
                methods.Add("totp");
            }

            if (security.Mfa.PasskeyEnabled && security.Mfa.PasskeySatisfiesMfa)
            {
                methods.Add("passkey");
            }

            return LoginOutcome.Enrollment(user, ticket.ChallengeId, ticket.CookieToken, methods);
        }

        if (mfaRequired)
        {
            // 两个因子都被平台关闭却又要求 MFA，属于配置矛盾：拒绝认证，不能降级为密码单因素。
            await AuditAsync("auth.mfa.unavailable", user.Id, user.UserName, "no_factor_enabled", ip, cancellationToken);
            return LoginOutcome.Failure(LoginStatus.MfaUnavailable, user);
        }

        return await CompleteAsync(user, authMethod, amr, ip, userAgent, cancellationToken, enrollmentRecoveryCodes);
    }

    public async Task<LoginOutcome> CompleteAsync(
        User user,
        string authMethod,
        IReadOnlyList<string> amr,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? enrollmentRecoveryCodes = null)
    {
        await mfaAttempts.ResetAsync(user, cancellationToken);

        var session = await sessionIssuer.IssueAsync(user, authMethod, amr, ip, userAgent, cancellationToken);
        await users.RecordLoginAsync(user, cancellationToken);

        await AuditAsync("auth.login.succeeded", user.Id, user.UserName, authMethod, ip, cancellationToken);

        return LoginOutcome.Success(user, session.Sid.ToString(), session.ExpiresAt, enrollmentRecoveryCodes);
    }

    private Task AuditAsync(
        string action,
        Guid? actorId,
        string? actorName,
        string reason,
        string? ip,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actorId,
            actorName,
            "user",
            actorId?.ToString(),
            $$"""{"reason":"{{reason}}"}""",
            ip,
            cancellationToken);
}
