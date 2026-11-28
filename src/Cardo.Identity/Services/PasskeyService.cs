using System.Text.Json;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security.WebAuthn;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

public sealed record PasskeyRegistrationOptions(string CeremonyId, string OptionsJson);

public sealed record PasskeyLoginOptions(string CeremonyId, string OptionsJson);

/// <summary>
/// Passkey 注册、登录与移除。断言通过后不直接发会话，交给 LoginService 统一判定 MFA 要求。
/// </summary>
public sealed class PasskeyService(
    CardoDbContext db,
    UserService users,
    PlatformSettingsStore settingsStore,
    Fido2ServerFactory serverFactory,
    PasskeyCeremonyStore ceremonies,
    LoginService loginService,
    SessionRevocationService sessionRevocations,
    AuditEventWriter audit,
    ILogger<PasskeyService> logger,
    IClock clock)
{
    public async Task<PasskeyRegistrationOptions> BeginRegistrationAsync(
        User user,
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
                UserVerification = UserVerificationRequirement.Preferred,
            },
            AttestationPreference = AttestationConveyancePreference.None,
        });

        var ceremonyId = ceremonies.Create(
            PasskeyCeremonyPurpose.Register,
            user.Id,
            options.ToJson(),
            suggestedName);

        return new PasskeyRegistrationOptions(ceremonyId, options.ToJson());
    }

    public async Task<Passkey> CompleteRegistrationAsync(
        User user,
        string ceremonyId,
        JsonElement attestation,
        string? name,
        CancellationToken cancellationToken)
    {
        var ceremony = ceremonies.Take(ceremonyId)
                       ?? throw BusinessErrorException.Invalid("ceremony_expired", "注册已超时，请重新开始。");

        if (ceremony.Purpose != PasskeyCeremonyPurpose.Register || ceremony.UserId != user.Id)
        {
            throw BusinessErrorException.Invalid("ceremony_invalid", "注册状态无效，请重新开始。");
        }

        var server = await serverFactory.CreateAsync(cancellationToken);
        var options = CredentialCreateOptions.FromJson(ceremony.OptionsJson);
        var response = Deserialize<AuthenticatorAttestationRawResponse>(attestation);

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
        catch (Fido2VerificationException)
        {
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
            null,
            null,
            cancellationToken);

        return passkey;
    }

    public async Task<PasskeyLoginOptions> BeginLoginAsync(
        string? userName,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        if (!snapshot.Security.Mfa.PasskeyEnabled)
        {
            throw BusinessErrorException.Invalid("passkey_disabled", "平台未启用通行密钥。");
        }

        User? user = null;
        if (!string.IsNullOrWhiteSpace(userName))
        {
            user = await users.FindByUserNameAsync(userName.Trim(), cancellationToken);
            if (user is not null && user.Status != UserStatuses.Active)
            {
                user = null;
            }
        }

        var allowed = user is null
            ? []
            : await db.Passkeys
                .AsNoTracking()
                .Where(x => x.UserId == user.Id)
                .Select(x => x.CredentialId)
                .ToListAsync(cancellationToken);

        var server = await serverFactory.CreateAsync(cancellationToken);
        var options = server.Fido2.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = allowed.Select(x => new PublicKeyCredentialDescriptor(x)).ToList(),
            UserVerification = UserVerificationRequirement.Preferred,
        });

        var ceremonyId = ceremonies.Create(
            PasskeyCeremonyPurpose.Login,
            user?.Id,
            options.ToJson(),
            null);

        return new PasskeyLoginOptions(ceremonyId, options.ToJson());
    }

    /// <summary>
    /// 敏感操作再认证的 Passkey 挑战。只允许当前用户自己的凭据，
    /// 验证通过后不建立新会话、不改变 auth_time。
    /// </summary>
    public async Task<PasskeyLoginOptions> BeginStepUpAsync(
        User user,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        if (!snapshot.Security.Mfa.PasskeyEnabled)
        {
            throw BusinessErrorException.Invalid("passkey_disabled", "平台未启用通行密钥。");
        }

        var allowed = await db.Passkeys
            .AsNoTracking()
            .Where(x => x.UserId == user.Id)
            .Select(x => x.CredentialId)
            .ToListAsync(cancellationToken);

        if (allowed.Count == 0)
        {
            throw BusinessErrorException.Invalid("passkey_not_found", "该账号未绑定通行密钥。");
        }

        var server = await serverFactory.CreateAsync(cancellationToken);
        var options = server.Fido2.GetAssertionOptions(new GetAssertionOptionsParams
        {
            AllowedCredentials = allowed.Select(x => new PublicKeyCredentialDescriptor(x)).ToList(),
            // 与登录流程保持一致。部分 Windows 密码管理器在 Required 下会停在
            // 系统选择框，不返回断言；Preferred 仍由认证器按自身能力执行用户验证。
            UserVerification = UserVerificationRequirement.Preferred,
        });

        var ceremonyId = ceremonies.Create(
            PasskeyCeremonyPurpose.StepUp,
            user.Id,
            options.ToJson(),
            null);

        return new PasskeyLoginOptions(ceremonyId, options.ToJson());
    }

    public async Task CompleteStepUpAsync(
        User user,
        string ceremonyId,
        JsonElement assertion,
        CancellationToken cancellationToken)
    {
        var ceremony = ceremonies.Take(ceremonyId)
                       ?? throw BusinessErrorException.Invalid("ceremony_expired", "验证已超时，请重新开始。");

        if (ceremony.Purpose != PasskeyCeremonyPurpose.StepUp || ceremony.UserId != user.Id)
        {
            throw BusinessErrorException.Invalid("ceremony_invalid", "验证状态无效，请重新开始。");
        }

        var options = AssertionOptions.FromJson(ceremony.OptionsJson);
        var response = Deserialize<AuthenticatorAssertionRawResponse>(assertion);

        var passkey = await db.Passkeys
                          .FirstOrDefaultAsync(
                              x => x.CredentialId == response.RawId && x.UserId == user.Id,
                              cancellationToken)
                      ?? throw BusinessErrorException.Invalid("passkey_not_found", "未找到该账号的通行密钥。");

        await VerifyAssertionAsync(user, passkey, options, response, cancellationToken);
    }

    public async Task<LoginOutcome> CompleteLoginAsync(
        string ceremonyId,
        JsonElement assertion,
        string? ip,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var ceremony = ceremonies.Take(ceremonyId)
                       ?? throw BusinessErrorException.Invalid("ceremony_expired", "登录已超时，请重新开始。");

        if (ceremony.Purpose != PasskeyCeremonyPurpose.Login)
        {
            throw BusinessErrorException.Invalid("ceremony_invalid", "登录状态无效，请重新开始。");
        }

        var options = AssertionOptions.FromJson(ceremony.OptionsJson);
        var response = Deserialize<AuthenticatorAssertionRawResponse>(assertion);

        var passkey = await db.Passkeys
                          .Include(x => x.User)
                          .FirstOrDefaultAsync(x => x.CredentialId == response.RawId, cancellationToken)
                      ?? throw BusinessErrorException.Invalid("passkey_not_found", "未找到通行密钥，请使用其他方式登录。");

        var user = passkey.User
                   ?? throw BusinessErrorException.Invalid("passkey_not_found", "未找到通行密钥，请使用其他方式登录。");

        if (user.Status != UserStatuses.Active)
        {
            throw BusinessErrorException.Invalid("account_disabled", "账号当前不可用。");
        }

        if (ceremony.UserId is { } expectedUser && expectedUser != user.Id)
        {
            throw BusinessErrorException.Invalid("ceremony_invalid", "登录状态无效，请重新开始。");
        }

        await VerifyAssertionAsync(user, passkey, options, response, cancellationToken);

        await audit.WriteAsync(
            "auth.passkey.succeeded",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            ip,
            cancellationToken);

        var security = (await settingsStore.GetAsync(cancellationToken)).Security;

        return await loginService.IssueOrChallengeAsync(
            user,
            security,
            ip,
            userAgent,
            cancellationToken,
            authMethod: SessionAuthMethods.Passkey,
            amr: [AuthenticationMethodReferences.Passkey]);
    }

    public async Task RemoveAsync(
        User user,
        Guid passkeyId,
        Guid? currentSid,
        CancellationToken cancellationToken)
    {
        var passkey = await db.Passkeys
                          .FirstOrDefaultAsync(x => x.Id == passkeyId && x.UserId == user.Id, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("Passkey");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Passkeys.Remove(passkey);
        await db.SaveChangesAsync(cancellationToken);

        await sessionRevocations.RevokeAllExceptAsync(
            user.Id,
            currentSid,
            cancellationToken,
            transaction.AsNpgsql());

        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "user.mfa.passkey.removed",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            null,
            cancellationToken);
    }

    public async Task<Passkey> RenameAsync(
        User user,
        Guid passkeyId,
        string name,
        CancellationToken cancellationToken)
    {
        var passkey = await db.Passkeys
                          .FirstOrDefaultAsync(x => x.Id == passkeyId && x.UserId == user.Id, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("Passkey");

        var trimmed = name.Trim();
        if (trimmed.Length is 0 or > 64)
        {
            throw BusinessErrorException.Invalid("invalid_name", "名称长度需在 1 到 64 个字符之间。");
        }

        passkey.Name = trimmed;
        await db.SaveChangesAsync(cancellationToken);
        return passkey;
    }

    public Task<List<Passkey>> ListAsync(Guid userId, CancellationToken cancellationToken)
        => db.Passkeys
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

    /// <summary>登录与 step-up 共用的断言校验与计数器推进。</summary>
    private async Task VerifyAssertionAsync(
        User user,
        Passkey passkey,
        AssertionOptions options,
        AuthenticatorAssertionRawResponse response,
        CancellationToken cancellationToken)
    {
        var server = await serverFactory.CreateAsync(cancellationToken);

        VerifyAssertionResult result;
        try
        {
            result = await server.Fido2.MakeAssertionAsync(
                new MakeAssertionParams
                {
                    AssertionResponse = response,
                    OriginalOptions = options,
                    StoredPublicKey = passkey.PublicKey,
                    StoredSignatureCounter = (uint)passkey.SignCount,
                    IsUserHandleOwnerOfCredentialIdCallback = (args, _) =>
                        Task.FromResult(
                            args.UserHandle is null
                            || args.UserHandle.AsSpan().SequenceEqual(user.Id.ToByteArray())),
                },
                cancellationToken);
        }
        catch (Fido2VerificationException ex)
        {
            logger.LogWarning(
                ex,
                "Passkey 断言校验失败：user={UserId} credential={CredentialId}。",
                user.Id,
                Convert.ToHexString(passkey.CredentialId));
            throw BusinessErrorException.Invalid("passkey_rejected", "通行密钥校验失败。");
        }

        passkey.SignCount = result.SignCount;
        passkey.LastUsedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private T Deserialize<T>(JsonElement element)
    {
        try
        {
            return element.Deserialize<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web))
                   ?? throw new JsonException("空响应");
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "通行密钥请求解析失败（{Type}）。", typeof(T).Name);
            throw BusinessErrorException.Invalid("invalid_response", "请求格式不正确。");
        }
    }
}
