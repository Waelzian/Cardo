using System.Net.Mail;
using Cardo.ControlPanel.Contracts;
using Cardo.Data;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.ControlPanel.Services;

/// <summary>
/// 控制面平台设置：平台名、公开地址、告警 SMTP 与证书提醒。
/// 身份设置（MFA/密码/OIDC/SMTP 身份邮件）归 IdP，不在这里读写。
/// </summary>
public sealed class PlatformSettingsService(
    PlatformSettingsStore store,
    CardoDbContext db,
    SmtpSecretProtector smtpSecrets,
    IEmailSender emailSender,
    AuditEventWriter audit,
    ILogger<PlatformSettingsService> logger)
{
    public async Task<ControlSettingsResponse> GetAsync(CancellationToken cancellationToken)
        => ToResponse(await store.GetAsync(cancellationToken));

    public async Task<ControlSettingsResponse> UpdateAsync(
        UpdateControlSettingsRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var current = await store.GetAsync(cancellationToken);
        var requestedBaseUrl = request.PublicBaseUrl.Trim().TrimEnd('/');

        // 对外地址是部署配置（Panel:PublicBaseUrl）的投影；界面修改会让 OIDC 回调与配置分叉。
        if (!string.IsNullOrWhiteSpace(current.PublicBaseUrl)
            && !string.Equals(
                current.PublicBaseUrl.TrimEnd('/'),
                requestedBaseUrl,
                StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessErrorException.Invalid(
                "public_base_url_managed",
                "面板访问地址由部署配置 Panel:PublicBaseUrl 决定；请修改配置并重启面板，不能在界面修改。");
        }

        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.PlatformName] = request.PlatformName.Trim(),
            [PlatformSettingKeys.PublicBaseUrl] = requestedBaseUrl,
        };

        if (request.Smtp is null || !request.Smtp.Enabled)
        {
            values[PlatformSettingKeys.SmtpEnabled] = "false";
        }
        else
        {
            values[PlatformSettingKeys.SmtpEnabled] = "true";
            values[PlatformSettingKeys.SmtpHost] = request.Smtp.Host!.Trim();
            values[PlatformSettingKeys.SmtpPort] = (request.Smtp.Port ?? 587).ToString();
            values[PlatformSettingKeys.SmtpUser] = request.Smtp.User;
            values[PlatformSettingKeys.SmtpFrom] = request.Smtp.From!.Trim();
            values[PlatformSettingKeys.SmtpUseStartTls] = request.Smtp.UseStartTls ? "true" : "false";

            if (!string.IsNullOrWhiteSpace(request.Smtp.Password))
            {
                values[PlatformSettingKeys.SmtpPassword] = smtpSecrets.Protect(request.Smtp.Password);
            }
        }

        if (request.PlatformAlerts is { } platformAlerts)
        {
            var recipients = NormalizeRecipients(platformAlerts.Recipients);
            var webhook = platformAlerts.WebhookUrl?.Trim();

            if (platformAlerts.Enabled && recipients.Count == 0 && string.IsNullOrWhiteSpace(webhook))
            {
                throw BusinessErrorException.Invalid(
                    "platform_alert_channel_required",
                    "启用平台告警时至少需要一个收件邮箱或 Webhook。");
            }

            values[PlatformSettingKeys.PlatformAlertEnabled] = platformAlerts.Enabled ? "true" : "false";
            values[PlatformSettingKeys.PlatformAlertRecipients] = string.Join(", ", recipients);
            values[PlatformSettingKeys.PlatformAlertWebhookUrl] = string.IsNullOrWhiteSpace(webhook) ? null : webhook;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await store.SaveAsync(values, actorId, cancellationToken);
        await audit.WriteAsync(
            "platform.settings.updated",
            actorId,
            actorName,
            "platform",
            null,
            null,
            ip,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ToResponse(await store.GetAsync(cancellationToken));
    }

    public async Task<ControlTestEmailResponse> SendTestEmailAsync(
        string to,
        CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);

        try
        {
            await emailSender.SendAsync(
                snapshot.Smtp,
                to.Trim(),
                $"{(string.IsNullOrWhiteSpace(snapshot.PlatformName) ? "Cardo" : snapshot.PlatformName)} 告警测试邮件",
                "<p>这是一封来自 Cardo 控制面的告警测试邮件。</p><p>收到即表示告警邮件配置可用。</p>",
                cancellationToken);

            return new ControlTestEmailResponse(true, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "发送控制面测试邮件失败：to={To}", to);
            return new ControlTestEmailResponse(false, "邮件发送失败，请检查 SMTP 配置。");
        }
    }

    public static Dictionary<string, string[]> Validate(UpdateControlSettingsRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.PlatformName)
            || request.PlatformName.Trim().Length > CardoLimits.PlatformNameMaxLength)
        {
            errors["platformName"] = ["平台名称不能为空且不能超过长度上限。"];
        }

        if (!Uri.TryCreate(request.PublicBaseUrl?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            errors["publicBaseUrl"] = ["控制面访问地址必须是完整的 http/https URL。"];
        }

        if (request.Smtp is { Enabled: true })
        {
            if (string.IsNullOrWhiteSpace(request.Smtp.Host))
            {
                errors["smtp.host"] = ["启用邮件时必须填写 SMTP 服务器地址。"];
            }

            if (string.IsNullOrWhiteSpace(request.Smtp.From)
                || !MailAddress.TryCreate(request.Smtp.From, out _))
            {
                errors["smtp.from"] = ["发件人邮箱不合法。"];
            }
        }

        if (request.PlatformAlerts is { } platformAlerts)
        {
            var recipients = platformAlerts.Recipients ?? [];

            if (platformAlerts.Enabled
                && recipients.Count == 0
                && string.IsNullOrWhiteSpace(platformAlerts.WebhookUrl))
            {
                errors["platformAlerts"] = ["启用平台告警时至少需要一个收件邮箱或 Webhook。"];
            }

            if (recipients.Count > 20)
            {
                errors["platformAlerts.recipients"] = ["平台告警收件人最多 20 个。"];
            }

            foreach (var recipient in recipients)
            {
                if (!MailAddress.TryCreate(recipient, out _))
                {
                    errors["platformAlerts.recipients"] = [$"平台告警收件邮箱不合法：{recipient}。"];
                    break;
                }
            }

            if (!string.IsNullOrWhiteSpace(platformAlerts.WebhookUrl)
                && (!Uri.TryCreate(platformAlerts.WebhookUrl.Trim(), UriKind.Absolute, out var webhook)
                    || webhook.Scheme is not ("http" or "https")))
            {
                errors["platformAlerts.webhookUrl"] = ["Webhook 必须是完整的 http/https URL。"];
            }
        }

        return errors;
    }

    private static ControlSettingsResponse ToResponse(PlatformSettingsSnapshot snapshot)
        => new(
            snapshot.PlatformName,
            snapshot.PublicBaseUrl,
            new ControlSmtpSettingsView(
                snapshot.Smtp.Enabled,
                snapshot.Smtp.Host,
                snapshot.Smtp.Port,
                snapshot.Smtp.User,
                !string.IsNullOrWhiteSpace(snapshot.Smtp.Password),
                snapshot.Smtp.From,
                snapshot.Smtp.UseStartTls),
            new PlatformAlertSettingsView(
                snapshot.PlatformAlerts.Enabled,
                snapshot.PlatformAlerts.Recipients,
                snapshot.PlatformAlerts.WebhookUrl),
            snapshot.InitializedAt);

    private static IReadOnlyList<string> NormalizeRecipients(IReadOnlyList<string>? values)
        => (values ?? [])
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
