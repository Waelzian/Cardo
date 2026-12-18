using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Platform.Health;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 指标告警评估：每 30 秒读取 1 分钟 rollup，按持续时长判定；
/// 同一规则/服务器只保留一个未恢复事件，恢复后写终态。通知交给独立队列投递。
/// </summary>
public sealed partial class AlertEvaluationService(
    IServiceScopeFactory scopeFactory,
    AlertNotificationQueue notifications,
    BackgroundServiceHealthRegistry backgroundHealth,
    ILogger<AlertEvaluationService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan HealthValidity = TimeSpan.FromMinutes(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        backgroundHealth.Report("metric-alerts", true, null, HealthValidity);

        do
        {
            try
            {
                await EvaluateAsync(stoppingToken);
                backgroundHealth.Report("metric-alerts", true, null, HealthValidity);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                backgroundHealth.Report("metric-alerts", false, ex.Message, HealthValidity);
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
        var metrics = scope.ServiceProvider.GetRequiredService<IServerMetricReader>();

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

            var from = now.UtcDateTime.AddSeconds(-(Math.Max(rule.DurationSeconds, 60) + 180));
            var pointsByServer = await metrics.QueryRollupPointsAsync(
                targets.Select(x => x.Id).ToList(),
                metric,
                expected,
                from,
                now.UtcDateTime,
                cancellationToken);

            foreach (var server in targets)
            {
                var key = (rule.Id, server.Id);
                evaluated.Add(key);

                var points = pointsByServer.GetValueOrDefault(server.Id) ?? [];
                var outcome = Evaluate(points, expected, rule, now);
                openByKey.TryGetValue(key, out var open);

                if (!outcome.HasData)
                {
                    // 数据缺失/陈旧/缺桶不是“恢复”：保持 firing，等待数据恢复后再判定。
                    if (open is not null)
                    {
                        open.LastEvaluatedAt = now;
                        await db.SaveChangesAsync(cancellationToken);
                    }

                    continue;
                }

                if (!outcome.Breached)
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
                        outcome.Value,
                        "recovered",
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
                        EnvironmentId = rule.EnvironmentId,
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
                await notifications.EnqueueAsync(
                    new AlertNotificationWork(open.Id, rule.Id, server.Id, true),
                    cancellationToken);
            }
        }
    }

}
