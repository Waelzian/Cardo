using System.Text.Json;
using Cardo.Identity.Settings;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Security.WebAuthn;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

public sealed record PasskeyLoginOptions(string CeremonyId, string OptionsJson);

/// <summary>
/// Passkey 主登录、step-up 与凭证管理。注册在 <see cref="PasskeyRegistrationService"/>，
/// 登录第二因素在 <see cref="PasskeyMfaService"/>。
/// </summary>
public sealed class PasskeyService(
    IdpDbContext db,
    UserService users,
    IdpSettingsStore settingsStore,
    Fido2ServerFactory serverFactory,
    PasskeyCeremonyStore ceremonies,
    PasskeyAssertionVerifier verifier,
    LoginService loginService,
    SessionRevocationService sessionRevocations,
    IdpAuditEventWriter audit)
{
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
            UserVerification = UserVerificationRequirement.Required,
        });

        var ceremonyId = ceremonies.Create(
            PasskeyCeremonyPurpose.Login,
            user?.Id,
            options.ToJson(),
            null);

        return new PasskeyLoginOptions(ceremonyId, options.ToJson());
    }

    /// <summary>
    /// 敏感操作再认证的 Passkey 挑战。只允许当前用户自己的、可作为 MFA 因子的凭据，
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
        var response = PasskeyAssertionVerifier.Deserialize(assertion);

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

        await verifier.VerifyAsync(user, passkey, options, response, cancellationToken);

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
        CancellationToken cancellationToken)
    {
        var passkey = await db.Passkeys
                          .FirstOrDefaultAsync(x => x.Id == passkeyId && x.UserId == user.Id, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("Passkey");

        var otherPasskeys = await db.Passkeys.CountAsync(
            x => x.UserId == user.Id
                 && x.Id != passkeyId
                 && x.MfaEligible,
            cancellationToken);
        var hasTotp = await users.HasTotpAsync(user.Id, cancellationToken);
        var passkeyEnabled = (await settingsStore.GetAsync(cancellationToken)).Security.Mfa.PasskeyEnabled;

        if (passkey.MfaEligible && passkeyEnabled && otherPasskeys == 0 && !hasTotp)
        {
            throw BusinessErrorException.Conflict(
                "last_factor",
                "这是最后一个多因素认证方式，请先绑定新的因子。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Passkeys.Remove(passkey);
        await db.SaveChangesAsync(cancellationToken);

        // 删除因子后当前会话也不再满足 MFA：连同派生令牌一起撤销，强制重新登录。
        await sessionRevocations.RevokeAllExceptAsync(
            user.Id,
            null,
            cancellationToken,
            transaction.AsNpgsql());

        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "user.mfa.passkey.removed",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            """{"currentSessionRevoked":true}""",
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
}
