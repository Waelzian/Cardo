using System.Text.Json;
using Cardo.Identity.Settings;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Security.WebAuthn;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>
/// 登录期的 Passkey 第二因素与强制绑定。所有挑战都绑定登录 challengeId，
/// 不能与主登录或账户页绑定混用。
/// </summary>
public sealed class PasskeyMfaService(
    IdpDbContext db,
    IdpSettingsStore settingsStore,
    Fido2ServerFactory serverFactory,
    PasskeyCeremonyStore ceremonies,
    PasskeyAssertionVerifier verifier,
    PasskeyRegistrationService registrations)
{
    public async Task<PasskeyLoginOptions> BeginVerificationAsync(
        User user,
        Guid challengeId,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        if (!snapshot.Security.Mfa.PasskeyEnabled)
        {
            throw BusinessErrorException.Invalid("passkey_disabled", "平台未启用通行密钥。");
        }

        if (!snapshot.Security.Mfa.PasskeySatisfiesMfa)
        {
            throw BusinessErrorException.Invalid(
                "passkey_not_satisfies_mfa",
                "当前设置下通行密钥不能作为 MFA 因子，请使用验证器或恢复码。");
        }

        var allowed = await db.Passkeys
            .AsNoTracking()
            .Where(x => x.UserId == user.Id && x.MfaEligible)
            .Select(x => x.CredentialId)
            .ToListAsync(cancellationToken);

        if (allowed.Count == 0)
        {
            throw BusinessErrorException.Invalid("passkey_not_found", "该账号未绑定可用于 MFA 的通行密钥。");
        }

        var server = await serverFactory.CreateAsync(cancellationToken);
        var options = server.Fido2.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = allowed.Select(x => new PublicKeyCredentialDescriptor(x)).ToList(),
            UserVerification = UserVerificationRequirement.Required,
        });

        var ceremonyId = ceremonies.Create(
            PasskeyCeremonyPurpose.MfaVerify,
            user.Id,
            options.ToJson(),
            null,
            challengeId);

        return new PasskeyLoginOptions(ceremonyId, options.ToJson());
    }

    public async Task CompleteVerificationAsync(
        User user,
        Guid challengeId,
        string ceremonyId,
        JsonElement assertion,
        CancellationToken cancellationToken)
    {
        var ceremony = ceremonies.Take(ceremonyId)
                       ?? throw BusinessErrorException.Invalid("ceremony_expired", "验证已超时，请重新开始。");

        if (ceremony.Purpose != PasskeyCeremonyPurpose.MfaVerify
            || ceremony.UserId != user.Id
            || ceremony.ChallengeId != challengeId)
        {
            throw BusinessErrorException.Invalid("ceremony_invalid", "验证状态无效，请重新开始。");
        }

        var options = AssertionOptions.FromJson(ceremony.OptionsJson);
        var response = PasskeyAssertionVerifier.Deserialize(assertion);

        var passkey = await db.Passkeys
                          .FirstOrDefaultAsync(
                              x => x.CredentialId == response.RawId
                                   && x.UserId == user.Id
                                   && x.MfaEligible,
                              cancellationToken)
                      ?? throw BusinessErrorException.Invalid("passkey_not_found", "未找到可用于 MFA 的通行密钥。");

        await verifier.VerifyAsync(user, passkey, options, response, cancellationToken);
    }

    public async Task<PasskeyRegistrationOptions> BeginEnrollmentAsync(
        User user,
        Guid challengeId,
        string? suggestedName,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        if (!snapshot.Security.Mfa.PasskeySatisfiesMfa)
        {
            throw BusinessErrorException.Invalid(
                "passkey_not_satisfies_mfa",
                "当前设置下通行密钥不能作为 MFA 因子，请改用验证器。");
        }

        return await registrations.BeginAsync(
            user,
            PasskeyCeremonyPurpose.MfaEnrollment,
            challengeId,
            suggestedName,
            cancellationToken);
    }

    public Task<PasskeyRegistrationResult> CompleteEnrollmentAsync(
        User user,
        Guid challengeId,
        string ceremonyId,
        JsonElement attestation,
        string? name,
        CancellationToken cancellationToken)
        => registrations.CompleteAsync(
            user,
            PasskeyCeremonyPurpose.MfaEnrollment,
            challengeId,
            ceremonyId,
            attestation,
            name,
            cancellationToken);
}
