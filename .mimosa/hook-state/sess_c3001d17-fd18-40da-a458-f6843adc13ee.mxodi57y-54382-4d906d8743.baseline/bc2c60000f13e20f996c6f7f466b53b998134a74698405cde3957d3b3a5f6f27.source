using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

/// <summary>登录期间的 MFA 验证：TOTP、恢复码与 Passkey 第二因素。</summary>
public sealed class LoginMfaService(
    LoginChallengeSupport support,
    UserService users,
    TotpService totp,
    RecoveryCodeService recoveryCodes,
    MfaAttemptService attempts,
    PasskeyMfaService passkeys,
    LoginService login)
{
    public async Task<LoginOutcome> VerifyTotpAsync(
        Guid challengeId,
        string? challengeToken,
        string code,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await support.LoadAsync(
            challengeId,
            challengeToken,
            LoginChallengePurpose.MfaVerify,
            ip,
            cancellationToken);

        await attempts.EnsureNotLockedAsync(user, ip, cancellationToken);

        var credential = await users.FindTotpCredentialAsync(user.Id, cancellationToken)
                         ?? throw BusinessErrorException.Invalid("challenge_invalid", "该账号未绑定 TOTP。");

        if (!await totp.VerifyAsync(credential, code, cancellationToken))
        {
            await support.FailAsync(
                challenge,
                user,
                AuthenticationMethodReferences.Totp,
                "invalid_code",
                "验证码不正确。",
                ip,
                cancellationToken);
        }

        await support.CompleteAsync(challenge, user, AuthenticationMethodReferences.Totp, ip, cancellationToken);
        return await login.CompleteAsync(
            user,
            challenge.AuthMethod,
            challenge.Amr.Append(AuthenticationMethodReferences.Totp).ToList(),
            ip,
            userAgent,
            cancellationToken);
    }

    public async Task<LoginOutcome> VerifyRecoveryAsync(
        Guid challengeId,
        string? challengeToken,
        string code,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await support.LoadAsync(
            challengeId,
            challengeToken,
            LoginChallengePurpose.MfaVerify,
            ip,
            cancellationToken);

        await attempts.EnsureNotLockedAsync(user, ip, cancellationToken);

        if (!await recoveryCodes.VerifyAndConsumeAsync(user, code, ip, cancellationToken))
        {
            await support.FailAsync(
                challenge,
                user,
                AuthenticationMethodReferences.Recovery,
                "invalid_code",
                "恢复码不正确。",
                ip,
                cancellationToken);
        }

        await support.CompleteAsync(challenge, user, AuthenticationMethodReferences.Recovery, ip, cancellationToken);
        return await login.CompleteAsync(
            user,
            challenge.AuthMethod,
            challenge.Amr.Append(AuthenticationMethodReferences.Recovery).ToList(),
            ip,
            userAgent,
            cancellationToken);
    }

    public async Task<PasskeyLoginOptions> BeginPasskeyAsync(
        Guid challengeId,
        string? challengeToken,
        string? ip,
        CancellationToken cancellationToken)
    {
        var (_, user) = await support.LoadAsync(
            challengeId,
            challengeToken,
            LoginChallengePurpose.MfaVerify,
            ip,
            cancellationToken);

        await attempts.EnsureNotLockedAsync(user, ip, cancellationToken);
        return await passkeys.BeginVerificationAsync(user, challengeId, cancellationToken);
    }

    public async Task<LoginOutcome> CompletePasskeyAsync(
        Guid challengeId,
        string? challengeToken,
        string ceremonyId,
        JsonElement assertion,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await support.LoadAsync(
            challengeId,
            challengeToken,
            LoginChallengePurpose.MfaVerify,
            ip,
            cancellationToken);

        await attempts.EnsureNotLockedAsync(user, ip, cancellationToken);

        try
        {
            await passkeys.CompleteVerificationAsync(user, challengeId, ceremonyId, assertion, cancellationToken);
        }
        catch (BusinessErrorException ex) when (ex.Code is "passkey_rejected" or "passkey_not_found")
        {
            await support.FailAsync(
                challenge,
                user,
                AuthenticationMethodReferences.Passkey,
                ex.Code,
                ex.Message,
                ip,
                cancellationToken);
        }

        await support.CompleteAsync(challenge, user, AuthenticationMethodReferences.Passkey, ip, cancellationToken);
        return await login.CompleteAsync(
            user,
            challenge.AuthMethod,
            challenge.Amr.Append(AuthenticationMethodReferences.Passkey).ToList(),
            ip,
            userAgent,
            cancellationToken);
    }
}
