using System.Net.Mail;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>告警规则的读写、校验与审计。规则变更不重算历史事件。</summary>
public sealed class AlertRuleService(
    CardoDbContext db,
    IEnvironmentContext envContext,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<AlertRuleResponse>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await db.AlertRules
            .AsNoTracking()
            .Where(x => x.EnvironmentId == envContext.EnvironmentId)
            .OrderByDescending(x => x.Enabled)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return rows.Select(ToResponse).ToList();
    }

    public async Task<AlertRuleResponse> CreateAsync(
        AlertRuleRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var values = await NormalizeAsync(request, cancellationToken);
        var now = clock.UtcNow;
        var rule = new AlertRule
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = envContext.EnvironmentId,
            CreatedByUserId = actor.Id,
            CreatedByName = ServerCommandSupport.Trim(actor.Name, 128),
            CreatedAt = now,
            UpdatedAt = now,
        };

        Apply(rule, values, now);
        db.AlertRules.Add(rule);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync("server.alert_rule.created", rule, actor, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return ToResponse(rule);
    }

    public async Task<AlertRuleResponse> UpdateAsync(
        Guid id,
        AlertRuleRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var rule = await db.AlertRules.FirstOrDefaultAsync(
                       x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId,
                       cancellationToken)
                   ?? throw BusinessErrorException.NotFound("告警规则");

        var values = await NormalizeAsync(request, cancellationToken);
        Apply(rule, values, clock.UtcNow);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync("server.alert_rule.updated", rule, actor, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return ToResponse(rule);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var rule = await db.AlertRules.FirstOrDefaultAsync(
                       x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId,
                       cancellationToken)
                   ?? throw BusinessErrorException.NotFound("告警规则");

        db.AlertRules.Remove(rule);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync("server.alert_rule.deleted", rule, actor, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private async Task<NormalizedRule> NormalizeAsync(
        AlertRuleRequest request,
        CancellationToken cancellationToken)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > 100 || name.Any(char.IsControl))
        {
            throw BusinessErrorException.InvalidField("invalid_name", "name", "规则名称需为 1 到 100 个字符，且不能包含控制字符。");
        }

        var metric = (request.Metric ?? string.Empty).Trim();
        if (!AlertMetrics.IsValid(metric))
        {
            throw BusinessErrorException.InvalidField("invalid_metric", "metric", "指标不在允许的白名单内。");
        }

        var comparator = (request.Comparator ?? string.Empty).Trim().ToLowerInvariant();
        if (!AlertComparators.IsValid(comparator))
        {
            throw BusinessErrorException.InvalidField("invalid_comparator", "comparator", "比较符不合法。");
        }

        if (!double.IsFinite(request.Threshold))
        {
            throw BusinessErrorException.InvalidField("invalid_threshold", "threshold", "阈值必须是有限数值。");
        }

        if (request.DurationSeconds is < 0 or > 86400)
        {
            throw BusinessErrorException.InvalidField("invalid_duration", "durationSeconds", "持续时长需在 0 到 86400 秒之间。");
        }

        var scopeMode = (request.ScopeMode ?? string.Empty).Trim().ToLowerInvariant();
        if (!AlertScopes.IsValid(scopeMode))
        {
            throw BusinessErrorException.InvalidField("invalid_scope", "scopeMode", "作用范围不合法。");
        }

        var scopeValue = string.IsNullOrWhiteSpace(request.ScopeValue) ? null : request.ScopeValue.Trim();
        if (scopeMode == AlertScopes.All)
        {
            scopeValue = null;
        }
        else if (scopeMode == AlertScopes.Server)
        {
            if (!Guid.TryParse(scopeValue, out var serverId)
                || !await db.Servers.AnyAsync(x => x.Id == serverId && x.DeletedAt == null, cancellationToken))
            {
                throw BusinessErrorException.InvalidField("invalid_scope", "scopeValue", "服务器不存在。");
            }

            scopeValue = serverId.ToString();
        }
        else if (scopeValue is null || scopeValue.Length > 64)
        {
            throw BusinessErrorException.InvalidField("invalid_scope", "scopeValue", "标签需为 1 到 64 个字符。");
        }

        if (request.SilenceMinutes is < 0 or > 1440)
        {
            throw BusinessErrorException.InvalidField("invalid_silence", "silenceMinutes", "静默窗口需在 0 到 1440 分钟之间。");
        }

        var recipients = ParseRecipients(request.EmailRecipients);
        if (request.EmailEnabled && recipients.Count == 0)
        {
            throw BusinessErrorException.InvalidField("invalid_recipients", "emailRecipients", "启用邮件通知时至少需要一个收件人。");
        }

        var webhookUrl = string.IsNullOrWhiteSpace(request.WebhookUrl) ? null : request.WebhookUrl.Trim();
        if (request.WebhookEnabled)
        {
            if (webhookUrl is null
                || webhookUrl.Length > 2048
                || !Uri.TryCreate(webhookUrl, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || !WebhookTargetPolicy.IsLiteralAllowed(uri))
            {
                throw BusinessErrorException.InvalidField(
                    "invalid_webhook",
                    "webhookUrl",
                    "Webhook 地址必须为可访问的 http(s) URL，且不能指向本机或链路本地地址。");
            }
        }

        return new NormalizedRule(
            name,
            metric,
            comparator,
            request.Threshold,
            request.DurationSeconds,
            scopeMode,
            scopeValue,
            request.EmailEnabled,
            recipients.Count == 0 ? null : string.Join(", ", recipients),
            request.WebhookEnabled,
            webhookUrl,
            request.SilenceMinutes,
            request.Enabled);
    }

    private static IReadOnlyList<string> ParseRecipients(string? value)
    {
        var recipients = (value ?? string.Empty)
            .Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (recipients.Count > 20)
        {
            throw BusinessErrorException.InvalidField("invalid_recipients", "emailRecipients", "收件人最多 20 个。");
        }

        foreach (var recipient in recipients)
        {
            if (!MailAddress.TryCreate(recipient, out _))
            {
                throw BusinessErrorException.InvalidField(
                    "invalid_recipients",
                    "emailRecipients",
                    $"收件邮箱不合法：{recipient}。");
            }
        }

        return recipients;
    }

    private static void Apply(AlertRule rule, NormalizedRule values, DateTimeOffset now)
    {
        rule.Name = values.Name;
        rule.Metric = values.Metric;
        rule.Comparator = values.Comparator;
        rule.Threshold = values.Threshold;
        rule.DurationSeconds = values.DurationSeconds;
        rule.ScopeMode = values.ScopeMode;
        rule.ScopeValue = values.ScopeValue;
        rule.EmailEnabled = values.EmailEnabled;
        rule.EmailRecipients = values.EmailRecipients;
        rule.WebhookEnabled = values.WebhookEnabled;
        rule.WebhookUrl = values.WebhookUrl;
        rule.SilenceMinutes = values.SilenceMinutes;
        rule.Enabled = values.Enabled;
        rule.UpdatedAt = now;
    }

    private Task WriteAuditAsync(
        string action,
        AlertRule rule,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "alert_rule",
            rule.Id.ToString(),
            JsonSerializer.Serialize(new { name = rule.Name, metric = rule.Metric, enabled = rule.Enabled }),
            actor.IpAddress,
            cancellationToken);

    private static AlertRuleResponse ToResponse(AlertRule rule)
        => new(
            rule.Id,
            rule.Name,
            rule.Metric,
            rule.Comparator,
            rule.Threshold,
            rule.DurationSeconds,
            rule.ScopeMode,
            rule.ScopeValue,
            rule.EmailEnabled,
            rule.EmailRecipients,
            rule.WebhookEnabled,
            rule.WebhookUrl,
            rule.SilenceMinutes,
            rule.Enabled,
            rule.CreatedByUserId,
            rule.CreatedByName,
            rule.CreatedAt,
            rule.UpdatedAt);

    private sealed record NormalizedRule(
        string Name,
        string Metric,
        string Comparator,
        double Threshold,
        int DurationSeconds,
        string ScopeMode,
        string? ScopeValue,
        bool EmailEnabled,
        string? EmailRecipients,
        bool WebhookEnabled,
        string? WebhookUrl,
        int SilenceMinutes,
        bool Enabled);
}
