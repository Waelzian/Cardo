using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

public sealed record TotpBeginResult(string Secret, string OtpAuthUri);

/// <summary>
/// TOTP 凭据的绑定、校验与移除。登录时的中间态编排在 LoginMfaService。
/// </summary>
public sealed class TotpService(
    IdpDbContext db,
    UserService users,
    TotpAuthenticator authenticator,
    TotpSecretProtector protector,
    PendingTotpStore pending,
    RecoveryCodeService recoveryCodes,
    IdpSettingsStore settingsStore,
    SessionRevocationService sessionRevocations,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public async Task<TotpBeginResult> BeginEnrollmentAsync(
        User user,
        string scope,
        CancellationToken cancellationToken)
    {
        if (await users.HasTotpAsync(user.Id, cancellationToken))
        {
            throw BusinessErrorException.Conflict("totp_already_bound", "该账号已绑定 TOTP，请先移除旧绑定。");
        }

        var snapshot = await settingsStore.GetAsync(cancellationToken);
        if (!snapshot.Security.Mfa.TotpEnabled)
        {
            throw BusinessErrorException.Invalid("totp_disabled", "平台未启用 TOTP。");
        }

        var secret = authenticator.GenerateSecret();
        pending.Save(scope, user.Id, secret);

        return new TotpBeginResult(
            secret,
            authenticator.BuildOtpAuthUri(snapshot.PlatformName, user.UserName, secret));
    }

    public async Task<IReadOnlyList<string>> ConfirmEnrollmentAsync(
        User user,
        string scope,
        string code,
        CancellationToken cancellationToken)
    {
        var enrollment = pending.Get(scope)
                         ?? throw BusinessErrorException.Invalid("enrollment_expired", "绑定已超时，请重新开始。");

        if (enrollment.UserId != user.Id)
        {
            throw BusinessErrorException.Invalid("enrollment_expired", "绑定已超时，请重新开始。");
        }

        var verification = authenticator.Verify(enrollment.Secret, code, lastUsedStep: null);
        if (!verification.Success)
        {
            throw BusinessErrorException.Invalid("invalid_code", "验证码不正确。");
        }

        if (await users.HasTotpAsync(user.Id, cancellationToken))
        {
            throw BusinessErrorException.Conflict("totp_already_bound", "该账号已绑定 TOTP，请先移除旧绑定。");
        }

        var now = clock.UtcNow;
        db.Credentials.Add(new Credential
        {
            Id = Guid.CreateVersion7(),
            UserId = user.Id,
            Type = CredentialTypes.Totp,
            Secret = protector.Protect(enrollment.Secret),
            Metadata = verification.Step?.ToString(),
            CreatedAt = now,
            UpdatedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        pending.Remove(scope);

        await audit.WriteAsync(
            "user.mfa.totp.bound",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            null,
            cancellationToken);

        // 首次绑定任一因子时强制生成恢复码，明文只返回这一次。
        return await recoveryCodes.EnsureGeneratedAsync(user, cancellationToken);
    }

    public async Task RemoveAsync(
        User user,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var credential = await users.FindTotpCredentialAsync(user.Id, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("TOTP 绑定");

        var otherMfaPasskeys = await db.Passkeys.CountAsync(
            x => x.UserId == user.Id && x.MfaEligible,
            cancellationToken);
        var totpEnabled = (await settingsStore.GetAsync(cancellationToken)).Security.Mfa.TotpEnabled;

        if (totpEnabled && otherMfaPasskeys == 0)
        {
            throw BusinessErrorException.Conflict(
                "last_factor",
                "这是最后一个多因素认证方式，请先绑定新的因子。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Credentials.Remove(credential);
        await db.SaveChangesAsync(cancellationToken);

        // 删除因子后当前会话也不再满足 MFA：连同派生令牌一起撤销，强制重新登录。
        await sessionRevocations.RevokeAllExceptAsync(
            user.Id,
            null,
            cancellationToken,
            transaction.AsNpgsql());

        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "user.mfa.totp.removed",
            actorId,
            actorName,
            "user",
            user.Id.ToString(),
            """{"currentSessionRevoked":true}""",
            null,
            cancellationToken);
    }

    /// <summary>校验验证码并记录已用时间步，成功后同一验证码不能再次使用。</summary>
    public async Task<bool> VerifyAsync(
        Credential credential,
        string code,
        CancellationToken cancellationToken)
    {
        var secret = protector.Unprotect(credential.Secret);
        if (secret is null)
        {
            throw BusinessErrorException.Invalid("totp_unavailable", "TOTP 配置无法读取，请联系管理员重置。");
        }

        var lastStep = long.TryParse(credential.Metadata, out var parsed) ? parsed : (long?)null;
        var verification = authenticator.Verify(secret, code, lastStep);

        if (!verification.Success || verification.Step is null)
        {
            return false;
        }

        credential.Metadata = verification.Step.Value.ToString();
        credential.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return true;
    }
}
