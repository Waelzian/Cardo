using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Cardo.Platform.Email;

public interface IEmailSender
{
    Task SendAsync(SmtpSettings settings, string to, string subject, string htmlBody, CancellationToken cancellationToken);

    Task SendAsync(
        SmtpSettings settings,
        IReadOnlyCollection<string> to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken);
}

public sealed class SmtpEmailSender : IEmailSender
{
    public Task SendAsync(
        SmtpSettings settings,
        string to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken)
        => SendAsync(settings, [to], subject, htmlBody, cancellationToken);

    public async Task SendAsync(
        SmtpSettings settings,
        IReadOnlyCollection<string> to,
        string subject,
        string htmlBody,
        CancellationToken cancellationToken)
    {
        if (!settings.Enabled)
        {
            throw new InvalidOperationException("邮件服务未启用。");
        }

        if (string.IsNullOrWhiteSpace(settings.Host) || string.IsNullOrWhiteSpace(settings.From))
        {
            throw new InvalidOperationException("邮件服务缺少服务器地址或发件人。");
        }

        if (to.Count == 0)
        {
            throw new InvalidOperationException("邮件收件人为空。");
        }

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(settings.From));

        foreach (var recipient in to)
        {
            message.To.Add(MailboxAddress.Parse(recipient));
        }

        message.Subject = subject;
        message.Body = new BodyBuilder { HtmlBody = htmlBody }.ToMessageBody();

        using var client = new SmtpClient();
        // 明确 false 时不允许自动升级 STARTTLS（本地 Mailpit 广播 STARTTLS 但证书不可信）。
        var socketOptions = settings.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None;

        await client.ConnectAsync(settings.Host, settings.Port, socketOptions, cancellationToken);

        if (!string.IsNullOrWhiteSpace(settings.User))
        {
            await client.AuthenticateAsync(settings.User, settings.Password ?? string.Empty, cancellationToken);
        }

        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }
}
