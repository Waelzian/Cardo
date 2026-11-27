using System.Net;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 证书提醒：状态变化立即发送，同一状态每 7 天重复；同类问题合并为一封邮件。
/// 提醒状态保存在独立表，避免后台任务更新证书行造成并发版本变化。
/// </summary>
public sealed class CertificateAlertService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<CertificateAlertService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RepeatAfter = TimeSpan.FromDays(7);

    private bool _smtpDisabledLogged;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ScanAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "证书提醒扫描失败。");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var settingsStore = scope.ServiceProvider.GetRequiredService<PlatformSettingsStore>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();

        var settings = await settingsStore.GetAsync(cancellationToken);
        var alerts = settings.CertificateAlerts;

        if (!alerts.Enabled || alerts.Recipients.Count == 0)
        {
            return;
        }

        if (!settings.Smtp.Enabled)
        {
            if (!_smtpDisabledLogged)
            {
                logger.LogWarning("证书提醒已启用，但 SMTP 未启用；本轮跳过。");
                _smtpDisabledLogged = true;
            }

            return;
        }

        _smtpDisabledLogged = false;

        var certificates = await db.GatewayCertificates
            .Include(x => x.AcmeIssuer)
            .Include(x => x.Deployment)
                .ThenInclude(x => x!.Environment)
            .Where(x => x.Deployment != null && x.Deployment.DeletedAt == null)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        var attention = certificates
            .Select(certificate => new AlertCandidate(
                certificate,
                CertificateLifecycle.EffectiveStatus(certificate, now)))
            .Where(x => CertificateLifecycle.NeedsAttention(x.Status))
            .ToList();

        var attentionIds = attention.Select(x => x.Certificate.Id).ToHashSet();
        var states = await db.CertificateAlertStates.ToListAsync(cancellationToken);
        var staleStates = states
            .Where(x => !attentionIds.Contains(x.CertificateId))
            .ToList();

        if (staleStates.Count > 0)
        {
            db.CertificateAlertStates.RemoveRange(staleStates);
        }

        var stateByCertificate = states
            .Where(x => attentionIds.Contains(x.CertificateId))
            .ToDictionary(x => x.CertificateId);
        var due = attention
            .Where(x => IsDue(stateByCertificate.GetValueOrDefault(x.Certificate.Id), x.Status, now))
            .ToList();

        if (due.Count == 0)
        {
            if (staleStates.Count > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        var subject = $"{settings.PlatformName} 证书提醒：{due.Count} 项需要关注";
        var body = BuildHtml(settings, due, now);

        try
        {
            await emailSender.SendAsync(
                settings.Smtp,
                alerts.Recipients,
                subject,
                body,
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "证书提醒邮件发送失败，下一轮重试。");
            return;
        }

        foreach (var candidate in due)
        {
            if (stateByCertificate.TryGetValue(candidate.Certificate.Id, out var state))
            {
                state.AlertedStatus = candidate.Status;
                state.AlertedAt = now;
                state.UpdatedAt = now;
            }
            else
            {
                db.CertificateAlertStates.Add(new CertificateAlertState
                {
                    CertificateId = candidate.Certificate.Id,
                    AlertedStatus = candidate.Status,
                    AlertedAt = now,
                    UpdatedAt = now,
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.certificate.alerted",
            null,
            "certificate-alert",
            "gateway_certificate",
            null,
            JsonSerializer.Serialize(new
            {
                count = due.Count,
                certificate_ids = due.Select(x => x.Certificate.Id),
                recipients = alerts.Recipients,
            }),
            null,
            cancellationToken);
    }

    private static bool IsDue(
        CertificateAlertState? state,
        string status,
        DateTimeOffset now)
        => state is null
           || state.AlertedStatus != status
           || state.AlertedAt <= now - RepeatAfter;

    private static string BuildHtml(
        PlatformSettingsSnapshot settings,
        IReadOnlyList<AlertCandidate> candidates,
        DateTimeOffset now)
    {
        var builder = new System.Text.StringBuilder();
        builder.Append("<p>以下证书需要关注：</p>");

        foreach (var group in candidates
                     .GroupBy(x => new
                     {
                         Environment = x.Certificate.Deployment?.Environment?.Name ?? string.Empty,
                         Deployment = x.Certificate.Deployment?.Name ?? string.Empty,
                     })
                     .OrderBy(x => x.Key.Environment, StringComparer.Ordinal)
                     .ThenBy(x => x.Key.Deployment, StringComparer.Ordinal))
        {
            var heading = string.IsNullOrWhiteSpace(group.Key.Environment)
                ? group.Key.Deployment
                : $"{group.Key.Environment} / {group.Key.Deployment}";

            builder.Append("<h3>").Append(E(heading)).Append("</h3>");
            builder.Append("<table cellpadding=\"6\" cellspacing=\"0\" border=\"0\">");
            builder.Append("<tr><th align=\"left\">证书</th><th align=\"left\">用途</th>")
                .Append("<th align=\"left\">状态</th><th align=\"left\">到期</th>")
                .Append("<th align=\"left\">域名</th></tr>");

            foreach (var candidate in group.OrderBy(x => x.Certificate.Name, StringComparer.Ordinal))
            {
                var certificate = candidate.Certificate;
                var domains = certificate.Snis.Count > 0 ? certificate.Snis : certificate.AcmeDomains;
                var expires = certificate.ExpiresAt is { } expiresAt
                    ? $"{expiresAt:yyyy-MM-dd HH:mm} UTC（{Remaining(expiresAt, now)}）"
                    : "—";

                builder.Append("<tr>")
                    .Append("<td>").Append(E(certificate.Name)).Append("</td>")
                    .Append("<td>").Append(E(certificate.Usage == CertificateUsages.Server ? "服务端证书" : "客户端证书")).Append("</td>")
                    .Append("<td>").Append(E(StatusLabel(candidate.Status))).Append("</td>")
                    .Append("<td>").Append(E(expires)).Append("</td>")
                    .Append("<td>").Append(E(domains.Count > 0 ? string.Join(", ", domains) : "—")).Append("</td>")
                    .Append("</tr>");

                if (!string.IsNullOrWhiteSpace(certificate.LastError))
                {
                    var error = certificate.LastError.Length > 300
                        ? certificate.LastError[..300]
                        : certificate.LastError;
                    builder.Append("<tr><td colspan=\"5\" style=\"color:#666\">")
                        .Append(E(error))
                        .Append("</td></tr>");
                }
            }

            builder.Append("</table>");

            if (!string.IsNullOrWhiteSpace(settings.PublicBaseUrl)
                && group.First().Certificate.Deployment is { } deployment)
            {
                var link = $"{settings.PublicBaseUrl.TrimEnd('/')}/gateway/certificates"
                           + $"?env={deployment.EnvironmentId}&dep={deployment.Id}";
                builder.Append("<p><a href=\"").Append(E(link)).Append("\">打开证书页</a></p>");
            }
        }

        return builder.ToString();
    }

    private static string Remaining(DateTimeOffset expiresAt, DateTimeOffset now)
    {
        var diff = expiresAt - now;
        var days = diff >= TimeSpan.Zero
            ? (int)Math.Ceiling(diff.TotalDays)
            : (int)Math.Floor(diff.TotalDays);

        return days < 0 ? $"已过期 {-days} 天" : $"剩余 {days} 天";
    }

    private static string StatusLabel(string status) => status switch
    {
        CertificateStatuses.Expiring => "即将到期",
        CertificateStatuses.Expired => "已过期",
        CertificateStatuses.Failed => "签发失败",
        CertificateStatuses.SyncPending => "待同步",
        CertificateStatuses.SyncFailed => "同步失败",
        _ => status,
    };

    private static string E(string value) => WebUtility.HtmlEncode(value);

    private sealed record AlertCandidate(GatewayCertificate Certificate, string Status);
}
