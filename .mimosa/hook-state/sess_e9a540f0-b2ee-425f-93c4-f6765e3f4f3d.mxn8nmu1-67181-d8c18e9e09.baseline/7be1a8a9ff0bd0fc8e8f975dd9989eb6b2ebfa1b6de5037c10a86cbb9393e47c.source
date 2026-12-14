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
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

public sealed record PasskeyRegistrationOptions(string CeremonyId, string OptionsJson);

public sealed record PasskeyRegistrationResult(Passkey Passkey, IReadOnlyList<string> RecoveryCodes);

/// <summary>
/// Passkey 注册。账户页绑定与登录期强制绑定共用；只有 UV=required 的注册
/// 才标记为 MFA 因子并生成恢复码。
/// </summary>
public sealed class PasskeyRegistrationService(
    IdpDbContext db,
    IdpSettingsStore settingsStore,
    Fido2ServerFactory serverFactory,
    PasskeyCeremonyStore ceremonies,
    RecoveryCodeService recoveryCodes,
    IdpAuditEventWriter audit,
    ILogger<PasskeyRegistrationService> logger,
    IClock clock)
{
    public async Task<PasskeyRegistrationOptions> BeginAsync(
        User user,
        PasskeyCeremonyPurpose purpose,
        Guid? challengeId,
        string? suggestedName,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        if (!snapshot.Security.Mfa.PasskeyEnabled)
        {
            throw BusinessErrorException.Invalid("passkey_disabled", "平台未启用通行密钥。");
        }

        var server = await serverFactory.CreateAsync(cancellationToken);
        var existing = await db.Passkeys
            .AsNoTracking()
            .Where(x => x.UserId == user.Id)
            .Select(x => x.CredentialId)
            .ToListAsync(cancellationToken);

        var options = server.Fido2.RequestNewCredential(new RequestNewCredentialParams
        {
            User = new Fido2User
            {
                Id = user.Id.ToByteArray(),
                Name = user.UserName,
                DisplayName = user.DisplayName,
            },
            ExcludeCredentials = existing.Select(x => new PublicKeyCredentialDescriptor(x)).ToList(),
            AuthenticatorSelection = new AuthenticatorSelection
            {
                ResidentKey = ResidentKeyRequirement.Preferred,
                // 作为 MFA 因子必须验证用户在场，不能用 UV=Preferred。
                UserVerification = UserVerificationRequirement.Required,
            },
            AttestationPreference = AttestationConveyancePreference.None,
        });

        var ceremonyId = ceremonies.Create(purpose, user.Id, options.ToJson(), suggestedName, challengeId);
        return new PasskeyRegistrationOptions(ceremonyId, options.ToJson());
    }

    public async Task<PasskeyRegistrationResult> CompleteAsync(
        User user,
        PasskeyCeremonyPurpose purpose,
        Guid? challengeId,
        string ceremonyId,
        JsonElement attestation,
        string? name,
        CancellationToken cancellationToken)
    {
        var ceremony = ceremonies.Take(ceremonyId)
                       ?? throw BusinessErrorException.Invalid("ceremony_expired", "注册已超时，请重新开始。");

        if (ceremony.Purpose != purpose
            || ceremony.UserId != user.Id
            || ceremony.ChallengeId != challengeId)
        {
            throw BusinessErrorException.Invalid("ceremony_invalid", "注册状态无效，请重新开始。");
        }

        var server = await serverFactory.CreateAsync(cancellationToken);
        var options = CredentialCreateOptions.FromJson(ceremony.OptionsJson);
        var response = Deserialize(attestation);

        RegisteredPublicKeyCredential result;
        try
        {
            result = await server.Fido2.MakeNewCredentialAsync(
                new MakeNewCredentialParams
                {
                    AttestationResponse = response,
                    OriginalOptions = options,
                    IsCredentialIdUniqueToUserCallback = async (args, token) =>
                        !await db.Passkeys.AnyAsync(x => x.CredentialId == args.CredentialId, token),
                },
                cancellationToken);
        }
        catch (Fido2VerificationException ex)
        {
            logger.LogWarning(ex, "Passkey 注册校验失败：user={UserId}", user.Id);
            throw BusinessErrorException.Invalid("passkey_rejected", "通行密钥校验失败。");
        }

        var now = clock.UtcNow;
        var displayName = string.IsNullOrWhiteSpace(name ?? ceremony.SuggestedName)
            ? "Passkey"
            : (name ?? ceremony.SuggestedName)!.Trim();

        var passkey = new Passkey
        {
            Id = Guid.CreateVersion7(),
            UserId = user.Id,
            CredentialId = result.Id,
            PublicKey = result.PublicKey,
            SignCount = result.SignCount,
            Transports = result.Transports is { Length: > 0 } transports
                ? string.Join(",", transports)
                : null,
            Aaguid = result.AaGuid,
            Name = displayName.Length > 64 ? displayName[..64] : displayName,
            IsDiscoverable = true,
            MfaEligible = true,
            CreatedAt = now,
        };

        db.Passkeys.Add(passkey);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "user.mfa.passkey.added",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            """{"mfaEligible":true}""",
            null,
            cancellationToken);

        // 首次绑定任一因子时强制生成恢复码，明文只返回这一次。
        var codes = await recoveryCodes.EnsureGeneratedAsync(user, cancellationToken);
        return new PasskeyRegistrationResult(passkey, codes);
    }

    private AuthenticatorAttestationRawResponse Deserialize(JsonElement element)
    {
        try
        {
            return element.Deserialize<AuthenticatorAttestationRawResponse>(
                       new JsonSerializerOptions(JsonSerializerDefaults.Web))
                   ?? throw new JsonException("空响应");
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "通行密钥请求解析失败。");
            throw BusinessErrorException.Invalid("invalid_response", "请求格式不正确。");
        }
    }
}
