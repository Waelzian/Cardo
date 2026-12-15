using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;

namespace Cardo.Identity.Services;

/// <summary>登录期强制绑定：TOTP 与 Passkey 两条路径，成功后继续签发会话。</summary>
public sealed class LoginEnrollmentService(
    LoginChallengeSupport support,
    TotpService totp,
    PasskeyMfaService passkeys,
    LoginService login)
{
    public async Task<TotpBeginResult> BeginTotpAsync(
        Guid challengeId,
        string? challengeToken,
        string? ip,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await support.LoadAsync(
            challengeId,
            challengeToken,
            LoginChallengePurpose.MfaEnrollment,
            ip,
            cancellationToken);

        return await totp.BeginEnrollmentAsync(user, Scope(challenge.Id), cancellationToken);
    }

    public async Task<LoginOutcome> CompleteTotpAsync(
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
            LoginChallengePurpose.MfaEnrollment,
            ip,
            cancellationToken);

        IReadOnlyList<string> codes;
        try
        {
            codes = await totp.ConfirmEnrollmentAsync(user, Scope(challenge.Id), code, cancellationToken);
        }
        catch (BusinessErrorException ex) when (ex.Code is "invalid_code" or "enrollment_expired")
        {
            await support.FailAsync(
                challenge,
                user,
                AuthenticationMethodReferences.Totp,
                ex.Code,
                ex.Message,
                ip,
                cancellationToken);
            throw;
        }

        await support.CompleteAsync(challenge, user, AuthenticationMethodReferences.Totp, ip, cancellationToken);
        return await login.CompleteAsync(
            user,
            challenge.AuthMethod,
            challenge.Amr.Append(AuthenticationMethodReferences.Totp).ToList(),
            ip,
            userAgent,
            cancellationToken,
            codes);
    }

    public async Task<PasskeyRegistrationOptions> BeginPasskeyAsync(
        Guid challengeId,
        string? challengeToken,
        string? name,
        string? ip,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await support.LoadAsync(
            challengeId,
            challengeToken,
            LoginChallengePurpose.MfaEnrollment,
            ip,
            cancellationToken);

        return await passkeys.BeginEnrollmentAsync(user, challenge.Id, name, cancellationToken);
    }

    public async Task<LoginOutcome> CompletePasskeyAsync(
        Guid challengeId,
        string? challengeToken,
        string ceremonyId,
        JsonElement attestation,
        string? name,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var (challenge, user) = await support.LoadAsync(
            challengeId,
            challengeToken,
            LoginChallengePurpose.MfaEnrollment,
            ip,
            cancellationToken);

        PasskeyRegistrationResult result;
        try
        {
            result = await passkeys.CompleteEnrollmentAsync(
                user,
                challenge.Id,
                ceremonyId,
                attestation,
                name,
                cancellationToken);
        }
        catch (BusinessErrorException ex) when (ex.Code is "passkey_rejected" or "ceremony_expired" or "ceremony_invalid")
        {
            await support.FailAsync(
                challenge,
                user,
                AuthenticationMethodReferences.Passkey,
                ex.Code,
                ex.Message,
                ip,
                cancellationToken);
            throw;
        }

        await support.CompleteAsync(challenge, user, AuthenticationMethodReferences.Passkey, ip, cancellationToken);
        return await login.CompleteAsync(
            user,
            challenge.AuthMethod,
            challenge.Amr.Append(AuthenticationMethodReferences.Passkey).ToList(),
            ip,
            userAgent,
            cancellationToken,
            result.RecoveryCodes);
    }

    private static string Scope(Guid challengeId) => $"login:{challengeId:D}";
}
