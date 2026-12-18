using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Platform.Http;
using Cardo.Platform.Notifications;
using Cardo.Observability.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Alerts;

/// <summary>平台告警通知：复用平台 SMTP 与 Webhook；单个渠道失败不影响另一个。</summary>
public sealed class PlatformAlertNotifier(
    CardoDbContext db,
    PlatformSettingsStore settingsStore,
    IEmailSender email,
    IHttpClientFactory httpClientFactory,
    AlertChannelDispatcher channelDispatcher,
    IOptions<PlatformAlertOptions> options,
    ILogger<PlatformAlertNotifier> logger)
{
    private readonly PlatformAlertOptions _options = options.Value;

    public async Task NotifyAsync(
        PlatformAlertEvent alert,
        bool resolved,
        CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var platform = settings.PlatformAlerts;

        var attempted = false;
        var errors = new List<string>(4);

        if (platform.Enabled && platform.Recipients.Count > 0)
        {
            attempted = true;

            try
            {
                if (!settings.Smtp.Enabled)
                {
                    throw new InvalidOperationException("平台未启用邮件发送。");
                }

                var subject = resolved
                    ? $"[Cardo] 告警恢复：{alert.Summary}"
                    : $"[Cardo] 告警触发：{alert.Summary}";

                await email.SendAsync(
                    settings.Smtp,
                    platform.Recipients,
                    subject,
                    BuildHtml(alert, resolved),
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "发送平台告警邮件失败：{AlertId}", alert.Id);
                errors.Add($"邮件：{ex.Message}");
            }
        }

        if (platform.Enabled && !string.IsNullOrWhiteSpace(platform.WebhookUrl))
        {
            attempted = true;

            try
            {
                if (!Uri.TryCreate(platform.WebhookUrl, UriKind.Absolute, out var webhookUri))
                {
                    throw new InvalidOperationException("Webhook 地址不合法。");
                }

                await SafeOutboundHttp.EnsureAllowedAsync(webhookUri, cancellationToken);
                var client = httpClientFactory.CreateClient("observability-alert-webhook");
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromMilliseconds(_options.WebhookTimeoutMs));

                using var response = await client.PostAsJsonAsync(
                    webhookUri,
                    new
                    {
                        evt = resolved ? "alert.resolved" : "alert.fired",
                        id = alert.Id,
                        kind = alert.Kind,
                        severity = alert.Severity,
                        subject = new
                        {
                            type = alert.SubjectType,
                            id = alert.SubjectId,
                            name = alert.SubjectName,
                        },
                        summary = alert.Summary,
                        startedAt = alert.StartedAt,
                        resolvedAt = alert.ResolvedAt,
                        detail = ParseDetail(alert.Detail),
                    },
                    timeout.Token);

                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException($"Webhook 返回 {(int)response.StatusCode}。");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "发送平台告警 Webhook 失败：{AlertId}", alert.Id);
                errors.Add($"Webhook：{ex.Message}");
            }
        }

        var dispatch = await channelDispatcher.DispatchAsync(
            new AlertNotificationMessage(
                EventKind: resolved ? "alert.resolved" : "alert.fired",
                Severity: alert.Severity,
                Title: resolved ? $"[Cardo] 告警恢复：{alert.Summary}" : $"[Cardo] 告警触发：{alert.Summary}",
                Summary: alert.Summary,
                SubjectType: alert.SubjectType,
                SubjectName: alert.SubjectName ?? alert.SubjectId,
                Resolved: resolved,
                StartedAt: alert.StartedAt,
                ResolvedAt: alert.ResolvedAt,
                Fields: new Dictionary<string, string>
                {
                    ["告警类型"] = alert.Kind,
                },
                Detail: ParseDetail(alert.Detail)),
            cancellationToken);
        if (dispatch.Attempted > 0)
        {
            attempted = true;
            errors.AddRange(dispatch.Errors);
        }

        if (!attempted)
        {
            return;
        }

        // 失败时记录 NotifyError 并由评估器在下一轮重试；不把失败伪装成“已成功通知”。
        alert.NotifiedAt = DateTimeOffset.UtcNow;
        alert.NotifyError = errors.Count == 0 ? null : string.Join("；", errors);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static JsonElement? ParseDetail(string detail)
    {
        try
        {
            using var document = JsonDocument.Parse(detail);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string BuildHtml(PlatformAlertEvent alert, bool resolved)
    {
        var state = resolved ? "已恢复" : "触发中";
        var color = resolved ? "#2f7d4f" : alert.Severity == PlatformAlertSeverities.Critical ? "#b3261e" : "#9a6700";

        // 网关/服务器名称等可能来自用户输入，写进 HTML 前统一编码。
        var summary = HtmlEncoder.Default.Encode(alert.Summary);
        var subjectName = HtmlEncoder.Default.Encode(alert.SubjectName ?? alert.SubjectId);
        var kind = HtmlEncoder.Default.Encode(alert.Kind);

        return $"""
            <div style="font-family:system-ui,-apple-system,'Segoe UI',sans-serif;line-height:1.6">
              <h2 style="margin:0 0 12px;color:{color}">{summary}</h2>
              <p style="margin:0 0 8px">状态：<strong>{state}</strong>　严重级：<strong>{alert.Severity}</strong></p>
              <p style="margin:0 0 8px">对象：{HtmlEncoder.Default.Encode(alert.SubjectType)} / {subjectName}</p>
              <p style="margin:0 0 8px">首次出现：{alert.StartedAt:u}</p>
              <p style="margin:0 0 8px">最近观察：{alert.LastSeenAt:u}</p>
              <p style="margin:0 0 8px">告警类型：<code>{kind}</code></p>
              <p style="margin:0">请到控制面「安全审计中心」按对应过滤条件查看上下文。</p>
            </div>
            """;
    }
}
