using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 指标告警评估：每 30 秒读取 1 分钟 rollup，按持续时长判定；
/// 同一规则/服务器只保留一个未恢复事件，恢复后写终态。通知交给独立队列投递。
/// </summary>
public sealed class AlertEvaluationService(
    IServiceScopeFactory scopeFactory,
    NpgsqlDataSource dataSource,
    AlertNotificationQueue notifications,
    ILogger<AlertEvaluationService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                await EvaluateAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "告警评估失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task EvaluateAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();

        // 关闭的规则也要参与收尾（事件需要恢复并通知），但不参与评估。
        var allRules = await db.AlertRules.AsNoTracking().ToListAsync(cancellationToken);
        var rules = allRules.Where(x => x.Enabled).ToList();
        var rulesById = allRules.ToDictionary(x => x.Id);

        var servers = await db.Servers
            .AsNoTracking()
            .Where(x => x.DeletedAt == null && x.Status == ServerStatuses.Active)
            .ToListAsync(cancellationToken);

        var openEvents = await db.AlertEvents
            .Where(x => x.ResolvedAt == null)
            .ToListAsync(cancellationToken);

        var openByKey = openEvents.GroupBy(x => (x.RuleId, x.ServerId))
            .ToDictionary(x => x.Key, x => x.First());
        var evaluated = new HashSet<(Guid RuleId, Guid ServerId)>();
        var now = clock.UtcNow;

        foreach (var rule in rules)
        {
            var metric = AlertMetrics.Find(rule.Metric);
            if (metric is null)
            {
                continue;
            }

            var expected = rule.DurationSeconds <= 0
                ? 1
                : Math.Max(1, (int)Math.Ceiling(rule.DurationSeconds / 60.0));

            var targets = Targets(rule, servers).ToList();
            if (targets.Count == 0)
            {
                continue;
            }

            var pointsByServer = await ReadPointsAsync(
                targets.Select(x => x.Id).ToList(),
                metric,
                expected,
                rule.DurationSeconds,
                now,
                cancellationToken);

            foreach (var server in targets)
            {
                var key = (rule.Id, server.Id);
                evaluated.Add(key);

                var points = pointsByServer.GetValueOrDefault(server.Id) ?? [];
                var outcome = Evaluate(points, expected, rule, now);
                openByKey.TryGetValue(key, out var open);

                if (!outcome.HasData || !outcome.Breached)
                {
                    if (open is null)
                    {
                        continue;
                    }

                    await ResolveAsync(
                        db,
                        audit,
                        open,
                        rule,
                        server,
                        outcome.HasData ? outcome.Value : open.ObservedValue,
                        outcome.HasData ? "recovered" : "data_unavailable",
                        now,
                        cancellationToken);
                    openByKey.Remove(key);
                    continue;
                }

                if (open is null)
                {
                    open = new AlertEvent
                    {
                        Id = Guid.CreateVersion7(),
                        RuleId = rule.Id,
                        ServerId = server.Id,
                        Metric = rule.Metric,
                        Comparator = rule.Comparator,
                        Threshold = rule.Threshold,
                        ObservedValue = outcome.Value,
                        State = AlertStates.Firing,
                        StartedAt = now,
                        LastEvaluatedAt = now,
                    };

                    db.AlertEvents.Add(open);
                    openByKey[key] = open;
                    await db.SaveChangesAsync(cancellationToken);

                    await audit.WriteAsync(
                        "server.alert.fired",
                        null,
                        "alert-evaluator",
                        "server",
                        server.Id.ToString(),
                        JsonSerializer.Serialize(new
                        {
                            rule.Id,
                            rule.Name,
                            metric = rule.Metric,
                            value = outcome.Value,
                            threshold = rule.Threshold,
                        }),
                        null,
                        cancellationToken,
                        actorType: "system");

                    await EnqueueAsync(db, open, rule, server, resolved: false, now, cancellationToken);
                    continue;
                }

                open.LastEvaluatedAt = now;
                open.ObservedValue = outcome.Value;
                open.Metric = rule.Metric;
                open.Comparator = rule.Comparator;
                open.Threshold = rule.Threshold;

                if (ShouldRenotify(rule, open, now))
                {
                    await EnqueueAsync(db, open, rule, server, resolved: false, now, cancellationToken);
                }
                else
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
            }
        }

        // 规则关闭、作用范围变化或服务器停用：未再被评估的 open 事件直接收敛。
        var serverById = servers.ToDictionary(x => x.Id);
        foreach (var (key, open) in openByKey.Where(x => !evaluated.Contains(x.Key)).ToList())
        {
            open.State = AlertStates.Resolved;
            open.ResolvedAt = now;
            open.LastEvaluatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            openByKey.Remove(key);

            rulesById.TryGetValue(open.RuleId, out var rule);
            serverById.TryGetValue(open.ServerId, out var server);

            await audit.WriteAsync(
                "server.alert.resolved",
                null,
                "alert-evaluator",
                "server",
                open.ServerId.ToString(),
                JsonSerializer.Serialize(new
                {
                    ruleId = open.RuleId,
                    ruleName = rule?.Name,
                    reason = "scope_changed",
                }),
                null,
                cancellationToken,
                actorType: "system");

            if (rule is not null && server is not null)
            {
                notifications.TryEnqueue(new AlertNotificationWork(open.Id, rule.Id, server.Id, true));
            }
        }
    }

    private static (bool HasData, bool Breached, double Value) Evaluate(
        IReadOnlyList<AlertMetricPoint> points,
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

    private async Task<Dictionary<Guid, List<AlertMetricPoint>>> ReadPointsAsync(
        IReadOnlyList<Guid> serverIds,
        AlertMetricDefinition metric,
        int limit,
        int durationSeconds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var from = now.UtcDateTime.AddSeconds(-(Math.Max(durationSeconds, 60) + 180));
        var sql = metric.IsDiskPercent
            ? """
              SELECT r.server_id, r.bucket_at, MAX(
                  (disk->>'usedBytes')::double precision * 100.0
                  / NULLIF((disk->>'totalBytes')::double precision, 0)) AS value
              FROM server.server_metric_rollups r
              CROSS JOIN LATERAL jsonb_array_elements(r.disks) AS disk
              WHERE r.server_id = ANY(@serverIds) AND r.bucket_at >= @from AND r.bucket_at <= @now
              GROUP BY r.server_id, r.bucket_at
              ORDER BY r.server_id, r.bucket_at DESC
              """
            : $"""
              SELECT server_id, bucket_at, {metric.Column}::double precision AS value
              FROM server.server_metric_rollups
              WHERE server_id = ANY(@serverIds) AND bucket_at >= @from AND bucket_at <= @now
              ORDER BY server_id, bucket_at DESC
              """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<AlertServerMetricPoint>(new CommandDefinition(
            sql,
            new { serverIds = serverIds.ToArray(), from, now = now.UtcDateTime },
            cancellationToken: cancellationToken));

        return rows
            .GroupBy(x => x.ServerId)
            .ToDictionary(
                x => x.Key,
                x => x.Take(limit).Select(point => new AlertMetricPoint(point.BucketAt, point.Value)).ToList());
    }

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

    /// <summary>入队前先落 LastNotifiedAt，避免多轮评估重复派发；投递失败由 worker 清空以允许重试。</summary>
    private async Task EnqueueAsync(
        CardoDbContext db,
        AlertEvent alert,
        AlertRule rule,
        ServerNode server,
        bool resolved,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        alert.LastNotifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        if (!notifications.TryEnqueue(new AlertNotificationWork(alert.Id, rule.Id, server.Id, resolved)))
        {
            alert.LastNotifiedAt = null;
            await db.SaveChangesAsync(cancellationToken);
            logger.LogWarning("告警通知队列已满，丢弃通知：rule={RuleId} server={ServerId}", rule.Id, server.Id);
        }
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

    public sealed record AlertMetricPoint(DateTime BucketAt, double Value);

    public sealed record AlertServerMetricPoint(Guid ServerId, DateTime BucketAt, double Value);
}
