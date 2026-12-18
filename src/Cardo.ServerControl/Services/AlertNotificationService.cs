using System.Net;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Platform.Email;
using Cardo.Platform.Notifications;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

public sealed record AlertNotificationResult(bool Attempted, bool Delivered, string? Error);

/// <summary>告警通知：复用平台 SMTP 与 webhook；单个渠道失败不影响另一个。</summary>
public sealed class AlertNotificationService(
    IEmailSender email,
    PlatformSettingsStore settingsStore,
    AlertWebhookClient webhook,
    AlertChannelDispatcher channelDispatcher,
    ILogger<AlertNotificationService> logger)
{
    public async Task<AlertNotificationResult> SendAsync(
        AlertRule rule,
        AlertEvent alert,
        ServerNode server,
        bool resolved,
        CancellationToken cancellationToken)
    {
        var attempted = false;
        var errors = new List<string>(2);

        if (rule.EmailEnabled && !string.IsNullOrWhiteSpace(rule.EmailRecipients))
        {
            attempted = true;
            try
            {
                var snapshot = await settingsStore.GetAsync(cancellationToken);
                if (!snapshot.Smtp.Enabled)
                {
                    throw new InvalidOperationException("平台未启用邮件发送。");
                }

                var recipients = rule.EmailRecipients
                    .Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                await email.SendAsync(
                    snapshot.Smtp,
                    recipients,
                    BuildSubject(rule, resolved),
                    BuildHtml(rule, alert, server, resolved),
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "发送告警邮件失败：rule={RuleId} server={ServerId}", rule.Id, server.Id);
                errors.Add($"邮件：{ex.Message}");
            }
        }

        if (rule.WebhookEnabled && !string.IsNullOrWhiteSpace(rule.WebhookUrl))
        {
            attempted = true;
            try
            {
                await webhook.SendAsync(
                    rule.WebhookUrl,
                    new
                    {
                        evt = resolved ? "alert.resolved" : "alert.fired",
                        ruleId = rule.Id,
                        ruleName = rule.Name,
                        serverId = server.Id,
                        serverName = server.Name,
                        metric = alert.Metric,
                        comparator = alert.Comparator,
                        threshold = alert.Threshold,
                        value = alert.ObservedValue,
                        startedAt = alert.StartedAt,
                        resolvedAt = alert.ResolvedAt,
                    },
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "发送告警 webhook 失败：rule={RuleId} server={ServerId}", rule.Id, server.Id);
                errors.Add($"Webhook：{ex.Message}");
            }
        }

        var unit = MetricUnit(rule.Metric);
        var observedText = $"{alert.ObservedValue:G6} {unit}".Trim();
        var thresholdText = $"{alert.Threshold:G6} {unit}".Trim();
        var dispatch = await channelDispatcher.DispatchAsync(
            new AlertNotificationMessage(
                EventKind: resolved ? "server.alert.resolved" : "server.alert.fired",
                Severity: AlertChannelSeverities.Warning,
                Title: BuildSubject(rule, resolved),
                Summary: $"{server.Name} 规则「{rule.Name}」{(resolved ? "已恢复" : "触发")}",
                SubjectType: "server",
                SubjectName: server.Name,
                Resolved: resolved,
                StartedAt: alert.StartedAt,
                ResolvedAt: alert.ResolvedAt,
                Fields: new Dictionary<string, string>
                {
                    ["指标"] = alert.Metric,
                    ["条件"] = $"{alert.Comparator} {thresholdText}",
                    ["观测值"] = observedText,
                }),
            cancellationToken,
            rule.EnvironmentId);
        if (dispatch.Attempted > 0)
        {
            attempted = true;
            errors.AddRange(dispatch.Errors);
        }

        return new AlertNotificationResult(
            attempted,
            attempted && errors.Count == 0,
            errors.Count == 0 ? null : string.Join("；", errors));
    }

    private static string BuildSubject(AlertRule rule, bool resolved)
        => resolved
            ? $"[Cardo] 告警恢复：{rule.Name}"
            : $"[Cardo] 告警触发：{rule.Name}";

    private static string BuildHtml(AlertRule rule, AlertEvent alert, ServerNode server, bool resolved)
    {
        var state = resolved ? "已恢复" : "触发";
        var value = $"{alert.ObservedValue:G6} {MetricUnit(rule.Metric)}".Trim();
        var threshold = $"{alert.Threshold:G6} {MetricUnit(rule.Metric)}".Trim();

        return $"""
            <p>告警规则 <strong>{WebUtility.HtmlEncode(rule.Name)}</strong> {state}。</p>
            <ul>
              <li>服务器：{WebUtility.HtmlEncode(server.Name)}</li>
              <li>指标：{WebUtility.HtmlEncode(alert.Metric)}</li>
              <li>条件：{WebUtility.HtmlEncode(alert.Comparator)} {WebUtility.HtmlEncode(threshold)}</li>
              <li>观测值：{WebUtility.HtmlEncode(value)}</li>
              <li>开始时间：{alert.StartedAt:O}</li>
              {(!resolved ? "" : $"<li>恢复时间：{alert.ResolvedAt:O}</li>")}
            </ul>
            """;
    }

    private static string MetricUnit(string metric)
        => Infrastructure.AlertMetrics.Find(metric)?.Unit ?? string.Empty;
}
