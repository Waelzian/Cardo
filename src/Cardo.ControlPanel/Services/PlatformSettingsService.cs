using System.Net.Mail;
using Cardo.ControlPanel.Contracts;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;

namespace Cardo.ControlPanel.Services;

/// <summary>
/// 控制面平台设置：平台名、公开地址、告警 SMTP 与证书提醒。
/// 身份设置（MFA/密码/OIDC/SMTP 身份邮件）归 IdP，不在这里读写。
/// </summary>
public sealed class PlatformSettingsService(
    PlatformSettingsStore store,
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
        var values = new Dictionary<string, string?>
        {
            [PlatformSettingKeys.PlatformName] = request.PlatformName.Trim(),
            [PlatformSettingKeys.PublicBaseUrl] = request.PublicBaseUrl.Trim().TrimEnd('/'),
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

        if (request.CertificateAlerts is { } alerts)
        {
            var recipients = NormalizeRecipients(alerts.Recipients);

            if (alerts.Enabled && recipients.Count == 0)
            {
                throw BusinessErrorException.Invalid(
                    "certificate_alert_recipients_required",
                    "启用证书提醒时至少需要一个收件邮箱。");
            }

            values[PlatformSettingKeys.CertificateAlertEnabled] = alerts.Enabled ? "true" : "false";
            values[PlatformSettingKeys.CertificateAlertRecipients] = string.Join(", ", recipients);
        }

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

        if (request.CertificateAlerts is { } alerts)
        {
            var recipients = alerts.Recipients ?? [];

            if (alerts.Enabled && recipients.Count == 0)
            {
                errors["certificateAlerts.recipients"] = ["启用证书提醒时至少需要一个收件邮箱。"];
            }

            if (recipients.Count > 20)
            {
                errors["certificateAlerts.recipients"] = ["证书提醒收件人最多 20 个。"];
            }

            foreach (var recipient in recipients)
            {
                if (!MailAddress.TryCreate(recipient, out _))
                {
                    errors["certificateAlerts.recipients"] = [$"证书提醒收件邮箱不合法：{recipient}。"];
                    break;
                }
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
            new CertificateAlertSettingsView(
                snapshot.CertificateAlerts.Enabled,
                snapshot.CertificateAlerts.Recipients),
            snapshot.InitializedAt);

    private static IReadOnlyList<string> NormalizeRecipients(IReadOnlyList<string>? values)
        => (values ?? [])
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
