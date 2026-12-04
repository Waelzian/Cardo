using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>
/// 自助注册与邮箱验证。注册成功不代表可登录，必须先完成邮箱验证。
/// </summary>
public sealed class RegistrationService(
    IdpDbContext db,
    UserService users,
    OneTimeTokenStore tokens,
    IdpSettingsStore settingsStore,
    IEmailSender emailSender,
    IdpAuditEventWriter audit,
    IClock clock,
    ILogger<RegistrationService> logger)
{
    public async Task RegisterAsync(
        string userName,
        string email,
        string displayName,
        string password,
        string? ip,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);

        if (!snapshot.Security.Registration.SelfRegistrationEnabled)
        {
            throw BusinessErrorException.Invalid("registration_disabled", "平台未开启自助注册。");
        }

        if (!snapshot.Smtp.Enabled)
        {
            throw BusinessErrorException.Invalid("email_unavailable", "邮件服务未配置，暂时无法完成注册。");
        }

        var passwordError = PasswordPolicy.Validate(password, snapshot.Security.Password);
        if (passwordError is not null)
        {
            throw BusinessErrorException.Invalid("weak_password", passwordError);
        }

        if (await users.UserNameExistsAsync(userName, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_user_name", "该登录名已被使用。");
        }

        if (await users.EmailExistsAsync(email, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_email", "该邮箱已被使用。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = await users.CreatePendingAsync(userName, email, displayName, password, cancellationToken);

        var (token, _) = await tokens.IssueAsync(
            OneTimeTokenKinds.EmailVerify,
            user.Id,
            user.Email,
            snapshot.Security.Registration.EmailVerificationLifetime,
            createdBy: null,
            cancellationToken);

        var url = InvitationService.BuildUrl(snapshot.Issuer, $"/verify-email/{token}");

        try
        {
            await emailSender.SendAsync(
                snapshot.Smtp,
                user.Email!,
                $"{snapshot.PlatformName}：验证你的邮箱",
                BuildVerificationBody(snapshot.PlatformName, user.DisplayName, url,
                    snapshot.Security.Registration.EmailVerificationLifetime),
                cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogWarning(ex, "注册验证邮件发送失败，登录名 {UserName}。", user.UserName);
            throw new BusinessErrorException(503, "email_send_failed", "验证邮件发送失败，请稍后重试。");
        }

        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "user.registration.requested",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            ip,
            cancellationToken);
    }

    public async Task VerifyEmailAsync(string token, string? ip, CancellationToken cancellationToken)
    {
        var record = await tokens.FindUsableAsync(OneTimeTokenKinds.EmailVerify, token, cancellationToken)
                     ?? throw BusinessErrorException.Invalid("invalid_verification", "验证链接无效或已过期。");

        var user = record.User
                   ?? throw BusinessErrorException.Invalid("invalid_verification", "验证链接无效或已过期。");

        var targetEmail = record.Email;
        if (string.IsNullOrWhiteSpace(targetEmail)
            || string.IsNullOrWhiteSpace(user.Email)
            || !string.Equals(
                UserService.Normalize(targetEmail),
                UserService.Normalize(user.Email),
                StringComparison.Ordinal))
        {
            // 链接签发后邮箱已变更：令牌作废，不能证明当前邮箱的所有权。
            tokens.Consume(record);
            await db.SaveChangesAsync(cancellationToken);
            throw BusinessErrorException.Invalid(
                "invalid_verification",
                "验证链接与当前邮箱不一致，请重新发送验证邮件。");
        }

        var now = clock.UtcNow;
        user.EmailVerifiedAt = now;
        user.UpdatedAt = now;

        if (user.Status == UserStatuses.Pending)
        {
            user.Status = UserStatuses.Active;
            user.ActivatedAt = now;
        }

        tokens.Consume(record);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "user.registration.verified",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            ip,
            cancellationToken);
    }

    /// <summary>
    /// 重新发送验证邮件。无论登录名是否存在都返回成功，避免账号枚举。
    /// </summary>
    public async Task ResendVerificationAsync(string userName, CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        if (!snapshot.Smtp.Enabled)
        {
            return;
        }

        var user = await users.FindByUserNameAsync(userName, cancellationToken);
        if (user is null
            || user.Status != UserStatuses.Pending
            || user.EmailVerifiedAt is not null
            || string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        var (token, _) = await tokens.IssueAsync(
            OneTimeTokenKinds.EmailVerify,
            user.Id,
            user.Email,
            snapshot.Security.Registration.EmailVerificationLifetime,
            createdBy: null,
            cancellationToken);

        var url = InvitationService.BuildUrl(snapshot.Issuer, $"/verify-email/{token}");

        try
        {
            await emailSender.SendAsync(
                snapshot.Smtp,
                user.Email,
                $"{snapshot.PlatformName}：验证你的邮箱",
                BuildVerificationBody(snapshot.PlatformName, user.DisplayName, url,
                    snapshot.Security.Registration.EmailVerificationLifetime),
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "重发验证邮件失败，登录名 {UserName}。", user.UserName);
        }
    }

    private static string BuildVerificationBody(
        string platformName,
        string displayName,
        string url,
        TimeSpan lifetime)
        => $"""
            <p>{System.Net.WebUtility.HtmlEncode(displayName)}，你好：</p>
            <p>感谢注册 {System.Net.WebUtility.HtmlEncode(platformName)}。请点击下面的链接验证邮箱，完成后即可登录。</p>
            <p><a href="{System.Net.WebUtility.HtmlEncode(url)}">{System.Net.WebUtility.HtmlEncode(url)}</a></p>
            <p>链接 {lifetime.TotalHours:0} 小时内有效，且只能使用一次。</p>
            """;
}
