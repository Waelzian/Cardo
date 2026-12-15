using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

public sealed partial class AlertEvaluationService
{
    private static (bool HasData, bool Breached, double Value) Evaluate(
        IReadOnlyList<ServerMetricPointValue> points,
        int expected,
        AlertRule rule,
        DateTimeOffset now)
    {
        if (points.Count < expected || expected <= 0)
        {
            return (false, false, points.Count > 0 ? points[0].Value : 0);
        }

        if (now.UtcDateTime - points[0].BucketAt > StaleAfter)
        {
            return (false, false, points[0].Value);
        }

        // 持续时长按连续采样桶判定；中间缺桶视为数据不可用，不把空洞当作持续满足。
        for (var index = 0; index < expected - 1; index++)
        {
            if (points[index].BucketAt - points[index + 1].BucketAt != TimeSpan.FromMinutes(1))
            {
                return (false, false, points[0].Value);
            }
        }

        var breached = points.Take(expected).All(point => Compare(point.Value, rule.Comparator, rule.Threshold));
        return (true, breached, points[0].Value);
    }

    private static IEnumerable<ServerNode> Targets(AlertRule rule, IReadOnlyList<ServerNode> servers)
        => rule.ScopeMode switch
        {
            AlertScopes.Server => servers.Where(x => string.Equals(x.Id.ToString(), rule.ScopeValue, StringComparison.Ordinal)),
            AlertScopes.Tag => servers.Where(x => ServerCommandSupport.ReadList(x.Tags)
                .Contains(rule.ScopeValue ?? string.Empty, StringComparer.Ordinal)),
            _ => servers,
        };

    private async Task ResolveAsync(
        CardoDbContext db,
        AuditEventWriter audit,
        AlertEvent open,
        AlertRule rule,
        ServerNode server,
        double value,
        string reason,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        open.State = AlertStates.Resolved;
        open.ResolvedAt = now;
        open.LastEvaluatedAt = now;
        open.ObservedValue = value;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.alert.resolved",
            null,
            "alert-evaluator",
            "server",
            server.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                rule.Id,
                rule.Name,
                metric = rule.Metric,
                value,
                threshold = rule.Threshold,
                reason,
            }),
            null,
            cancellationToken,
            actorType: "system");

        await EnqueueAsync(db, open, rule, server, resolved: true, now, cancellationToken);
    }

    /// <summary>
    /// 先确认入队再落 LastNotifiedAt：队列满时等待空位而不是静默丢弃；
    /// 投递失败仍由 worker 清空时间戳，让下一轮评估重试。
    /// </summary>
    private async Task EnqueueAsync(
        CardoDbContext db,
        AlertEvent alert,
        AlertRule rule,
        ServerNode server,
        bool resolved,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await notifications.EnqueueAsync(
            new AlertNotificationWork(alert.Id, rule.Id, server.Id, resolved),
            cancellationToken);

        alert.LastNotifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool Compare(double value, string comparator, double threshold)
        => comparator switch
        {
            AlertComparators.GreaterThan => value > threshold,
            AlertComparators.GreaterOrEqual => value >= threshold,
            AlertComparators.LessThan => value < threshold,
            AlertComparators.LessOrEqual => value <= threshold,
            _ => false,
        };

    private static bool ShouldRenotify(AlertRule rule, AlertEvent alert, DateTimeOffset now)
    {
        if (rule.SilenceMinutes <= 0)
        {
            return false;
        }

        var baseline = alert.LastNotifiedAt ?? alert.StartedAt;
        return now - baseline >= TimeSpan.FromMinutes(rule.SilenceMinutes);
    }
}
