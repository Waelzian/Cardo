using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>
/// 一次性邀请：签发链接、预览、接受并激活。
/// 邀请接受只设置初始密码，不改变邮箱验证状态（邀请链接不等于邮箱所有权证明）。
/// </summary>
public sealed class InvitationService(
    IdpDbContext db,
    OneTimeTokenStore tokens,
    IdpSettingsStore settingsStore,
    Argon2PasswordHasher hasher,
    IEmailSender emailSender,
    IdpAuditEventWriter audit,
    IClock clock,
    ILogger<InvitationService> logger)
{
    public async Task<InvitationResult> IssueAsync(
        User user,
        Guid? actorId,
        bool sendEmail,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        var lifetime = snapshot.Security.Session.InvitationLifetime;

        var (token, record) = await tokens.IssueAsync(
            OneTimeTokenKinds.Invite,
            user.Id,
            user.Email,
            lifetime,
            actorId,
            cancellationToken);

        var url = BuildUrl(snapshot.Issuer, $"/invite/{token}");
        var sent = false;

        if (sendEmail && !string.IsNullOrWhiteSpace(user.Email) && snapshot.Smtp.Enabled)
        {
            sent = await TrySendAsync(
                snapshot,
                user.Email,
                $"{snapshot.PlatformName}：激活你的账号",
                BuildInvitationBody(snapshot.PlatformName, user.DisplayName, url, lifetime),
                cancellationToken);
        }

        await audit.WriteAsync(
            "user.invitation.issued",
            actorId,
            null,
            "user",
            user.Id.ToString(),
            $$"""{"emailSent":{{(sent ? "true" : "false")}}}""",
            null,
            cancellationToken);

        return new InvitationResult(url, record.ExpiresAt, sent);
    }

    public async Task<InvitationPreview?> PreviewAsync(string token, CancellationToken cancellationToken)
    {
        var record = await tokens.FindUsableAsync(OneTimeTokenKinds.Invite, token, cancellationToken);
        if (record?.User is null)
        {
            return null;
        }

        if (record.User.Status != UserStatuses.Pending)
        {
            return null;
        }

        return new InvitationPreview(
            record.User.Id,
            record.User.UserName,
            record.User.DisplayName,
            record.User.Email,
            record.ExpiresAt);
    }

    public async Task<string> AcceptAsync(
        string token,
        string password,
        string? ip,
        CancellationToken cancellationToken)
    {
        var record = await tokens.FindUsableAsync(OneTimeTokenKinds.Invite, token, cancellationToken)
                     ?? throw BusinessErrorException.Invalid("invalid_invitation", "邀请链接无效或已过期。");

        var user = record.User
                   ?? throw BusinessErrorException.Invalid("invalid_invitation", "邀请链接无效或已过期。");

        if (user.Status != UserStatuses.Pending)
        {
            throw BusinessErrorException.Invalid("invalid_invitation", "该邀请已被使用。");
        }

        var snapshot = await settingsStore.GetAsync(cancellationToken);
        var passwordError = PasswordPolicy.Validate(password, snapshot.Security.Password);
        if (passwordError is not null)
        {
            throw BusinessErrorException.Invalid("weak_password", passwordError);
        }

        var now = clock.UtcNow;
        var credential = await db.Credentials.FirstOrDefaultAsync(
            x => x.UserId == user.Id && x.Type == CredentialTypes.Password,
            cancellationToken);

        if (credential is null)
        {
            db.Credentials.Add(new Credential
            {
                Id = Guid.CreateVersion7(),
                UserId = user.Id,
                Type = CredentialTypes.Password,
                Secret = hasher.Hash(password),
                CreatedAt = now,
                UpdatedAt = now,
            });
        }
        else
        {
            throw BusinessErrorException.Invalid("invalid_invitation", "该邀请已被使用。");
        }

        user.Status = UserStatuses.Active;
        user.ActivatedAt = now;
        user.UpdatedAt = now;
        tokens.Consume(record);

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "user.invitation.accepted",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            ip,
            cancellationToken);

        return user.UserName;
    }

    /// <summary>重新签发邀请。旧链接立即失效。</summary>
    public async Task<InvitationResult> ResendAsync(
        User user,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        if (user.Status != UserStatuses.Pending)
        {
            throw BusinessErrorException.Invalid("user_not_pending", "只有待激活的账号可以重发邀请。");
        }

        return await IssueAsync(user, actorId, sendEmail: true, cancellationToken);
    }

    private async Task<bool> TrySendAsync(
        IdpSettingsSnapshot snapshot,
        string to,
        string subject,
        string html,
        CancellationToken cancellationToken)
    {
        try
        {
            await emailSender.SendAsync(snapshot.Smtp, to, subject, html, cancellationToken);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "邀请邮件发送失败，收件人 {Recipient}。", to);
            return false;
        }
    }

    internal static string BuildUrl(string? publicBaseUrl, string path)
    {
        var baseUrl = CardoUrl.RequireOrigin(publicBaseUrl, "Idp:Issuer");
        return CardoUrl.Combine(baseUrl, path);
    }

    private static string BuildInvitationBody(
        string platformName,
        string displayName,
        string url,
        TimeSpan lifetime)
        => $"""
            <p>{System.Net.WebUtility.HtmlEncode(displayName)}，你好：</p>
            <p>{System.Net.WebUtility.HtmlEncode(platformName)} 为你创建了账号。请点击下面的链接设置初始密码并激活账号。</p>
            <p><a href="{System.Net.WebUtility.HtmlEncode(url)}">{System.Net.WebUtility.HtmlEncode(url)}</a></p>
            <p>链接 {lifetime.TotalHours:0} 小时内有效，且只能使用一次。</p>
            <p>如果不是你本人操作，请忽略这封邮件。</p>
            """;
}
