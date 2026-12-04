using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>
/// 账户资料：显示名称与邮箱。邮箱变更必须由新地址确认，确认链接只绑定新地址本身；
/// 旧链接在新链接签发时自动作废。
/// </summary>
public sealed class AccountProfileService(
    IdpDbContext db,
    UserService users,
    IdpSettingsStore settingsStore,
    OneTimeTokenStore tokens,
    IEmailSender emailSender,
    IdpAuditEventWriter audit,
    IClock clock,
    ILogger<AccountProfileService> logger)
{
    public async Task UpdateDisplayNameAsync(
        User user,
        string displayName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var trimmed = displayName.Trim();
        if (string.Equals(user.DisplayName, trimmed, StringComparison.Ordinal))
        {
            return;
        }

        user.DisplayName = trimmed;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "account.profile.updated",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            """{"field":"display_name"}""",
            ip,
            cancellationToken);
    }

    public async Task RequestEmailChangeAsync(
        User user,
        string newEmail,
        string? ip,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        var trimmed = newEmail.Trim();
        var normalized = UserService.Normalize(trimmed);

        if (string.Equals(normalized, user.NormalizedEmail, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("email_unchanged", "新邮箱与当前邮箱相同。");
        }

        if (await users.EmailExistsAsync(trimmed, cancellationToken))
        {
            throw BusinessErrorException.Conflict("email_taken", "该邮箱已被使用。");
        }

        if (!snapshot.Smtp.Enabled)
        {
            throw BusinessErrorException.Conflict("email_unavailable", "邮件服务未启用，无法验证新邮箱。");
        }

        var lifetime = snapshot.Security.Registration.EmailVerificationLifetime;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var (token, _) = await tokens.IssueAsync(
            OneTimeTokenKinds.EmailChange,
            user.Id,
            trimmed,
            lifetime,
            createdBy: null,
            cancellationToken);

        var url = InvitationService.BuildUrl(snapshot.Issuer, $"/account/email/verify/{token}");

        try
        {
            await emailSender.SendAsync(
                snapshot.Smtp,
                trimmed,
                $"{snapshot.PlatformName}：确认新邮箱",
                BuildChangeBody(snapshot.PlatformName, user.DisplayName, url, lifetime),
                cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogWarning(ex, "更换邮箱验证邮件发送失败，登录名 {UserName}。", user.UserName);
            throw new BusinessErrorException(503, "email_send_failed", "验证邮件发送失败，请稍后重试。");
        }

        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "account.email.change_requested",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            ip,
            cancellationToken);
    }

    public async Task ConfirmEmailChangeAsync(
        string token,
        string? ip,
        CancellationToken cancellationToken)
    {
        var record = await tokens.FindUsableAsync(OneTimeTokenKinds.EmailChange, token, cancellationToken)
                     ?? throw InvalidLink();

        var user = record.User ?? throw InvalidLink();
        if (user.Status != UserStatuses.Active || string.IsNullOrWhiteSpace(record.Email))
        {
            throw InvalidLink();
        }

        var newEmail = record.Email.Trim();
        var normalized = UserService.Normalize(newEmail);

        if (string.Equals(normalized, user.NormalizedEmail, StringComparison.Ordinal))
        {
            tokens.Consume(record);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        if (await users.EmailExistsAsync(newEmail, cancellationToken))
        {
            throw BusinessErrorException.Conflict("email_taken", "该邮箱已被使用。");
        }

        var now = clock.UtcNow;
        user.Email = newEmail;
        user.NormalizedEmail = normalized;
        user.EmailVerifiedAt = now;
        user.UpdatedAt = now;

        tokens.Consume(record);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // 并发下另一个账号刚占用了该地址。
            throw BusinessErrorException.Conflict("email_taken", "该邮箱已被使用。");
        }

        await audit.WriteAsync(
            "account.email.changed",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            ip,
            cancellationToken);
    }

    private static BusinessErrorException InvalidLink()
        => BusinessErrorException.Invalid("invalid_verification", "验证链接无效或已过期。");

    private static string BuildChangeBody(
        string platformName,
        string displayName,
        string url,
        TimeSpan lifetime)
        => $"""
            <p>{System.Net.WebUtility.HtmlEncode(displayName)}，你好：</p>
            <p>请点击下面的链接把 {System.Net.WebUtility.HtmlEncode(platformName)} 账号的邮箱改为这个地址。</p>
            <p><a href="{System.Net.WebUtility.HtmlEncode(url)}">{System.Net.WebUtility.HtmlEncode(url)}</a></p>
            <p>链接 {lifetime.TotalHours:0} 小时内有效，且只能使用一次。</p>
            """;
}
