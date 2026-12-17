using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Infrastructure;
using Cardo.Platform;
using Cardo.Platform.Health;
using Cardo.Platform.Observability;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Alerts;

/// <summary>
/// 内置平台观测告警：候选由 <see cref="PlatformAlertCandidateCollector"/> 生成；
/// 本类只负责 upsert、恢复、审计与通知，事件写 platform.observability_alerts。
/// </summary>
public sealed class PlatformAlertEvaluator(
    IServiceScopeFactory scopeFactory,
    PlatformAlertCandidateCollector candidates,
    CardoMetrics metrics,
    BackgroundServiceHealthRegistry backgroundHealth,
    IOptions<PlatformAlertOptions> options,
    ILogger<PlatformAlertEvaluator> logger) : BackgroundService
{
    private readonly PlatformAlertOptions _options = options.Value;
    private TimeSpan HealthValidity =>
        TimeSpan.FromSeconds(Math.Max(30, _options.EvaluateSeconds * 3));

    public async Task EvaluateOnceAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var notifier = scope.ServiceProvider.GetRequiredService<PlatformAlertNotifier>();
        var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var now = clock.UtcNow;

        // 多实例会同时评估：firing 唯一索引让后提交方整批回滚。事务级 advisory lock
        // 把评估收敛为单执行者，未抢到锁的实例跳过本轮，由下一轮定时器自然重试。
        await using var evaluationLock = await db.Database.BeginTransactionAsync(cancellationToken);
        var lockAcquired = await db.Database
            .SqlQueryRaw<bool>(
                """SELECT pg_try_advisory_xact_lock(hashtext('cardo.platform_alert_evaluator')) AS "Value" """)
            .SingleAsync(cancellationToken);

        if (!lockAcquired)
        {
            logger.LogDebug("另一个实例正在评估平台告警，本轮跳过。");
            await evaluationLock.RollbackAsync(cancellationToken);
            return;
        }

        var (collected, evaluatedKinds, unavailableKeys) = await candidates.CollectAsync(db, now, cancellationToken);

        var open = await db.PlatformAlertEvents
            .Where(x => x.State == PlatformAlertStates.Firing)
            .ToListAsync(cancellationToken);

        var openByKey = open.ToDictionary(x => Key(x), StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var newAlerts = new List<PlatformAlertEvent>();
        var repeatAlerts = new List<PlatformAlertEvent>();
        var resolvedAlerts = new List<PlatformAlertEvent>();
        var candidatesByKey = collected.ToDictionary(x => Key(x), StringComparer.Ordinal);

        foreach (var (key, candidate) in candidatesByKey)
        {
            seen.Add(key);

            if (openByKey.TryGetValue(key, out var existing))
            {
                existing.Severity = candidate.Severity;
                existing.Summary = candidate.Summary;
                existing.Detail = candidate.Detail.ToJsonString();
                existing.LastSeenAt = now;

                if (existing.NotifiedAt is null
                    || existing.NotifiedAt < now.AddMinutes(-_options.NotifyIntervalMinutes)
                    || (existing.NotifyError is not null
                        && existing.NotifiedAt < now.AddMinutes(-1)))
                {
                    repeatAlerts.Add(existing);
                }

                continue;
            }

            var alert = new PlatformAlertEvent
            {
                Id = Guid.CreateVersion7(),
                Kind = candidate.Kind,
                SubjectType = candidate.SubjectType,
                SubjectId = candidate.SubjectId,
                SubjectName = candidate.SubjectName,
                Severity = candidate.Severity,
                State = PlatformAlertStates.Firing,
                Summary = candidate.Summary,
                Detail = candidate.Detail.ToJsonString(),
                StartedAt = now,
                LastSeenAt = now,
            };

            db.PlatformAlertEvents.Add(alert);
            newAlerts.Add(alert);
        }

        foreach (var stale in open)
        {
            if (!evaluatedKinds.Contains(stale.Kind)
                || seen.Contains(Key(stale))
                || unavailableKeys.Contains(Key(stale)))
            {
                continue;
            }

            stale.State = PlatformAlertStates.Resolved;
            stale.ResolvedAt = now;
            stale.LastSeenAt = now;
            resolvedAlerts.Add(stale);
        }

        if (newAlerts.Count > 0 || resolvedAlerts.Count > 0 || collected.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        // 先释放评估锁与事务，再执行审计写入和 SMTP/Webhook 通知，避免网络耗时占用数据库事务。
        await evaluationLock.CommitAsync(cancellationToken);

        foreach (var alert in newAlerts)
        {
            await audit.WriteAsync(
                "platform.alert.fired",
                null,
                "system",
                alert.SubjectType,
                alert.SubjectId,
                alert.Detail,
                null,
                cancellationToken,
                actorType: "system");

            await notifier.NotifyAsync(alert, false, cancellationToken);
        }

        foreach (var alert in repeatAlerts)
        {
            await notifier.NotifyAsync(alert, false, cancellationToken);
        }

        foreach (var alert in resolvedAlerts)
        {
            await audit.WriteAsync(
                "platform.alert.resolved",
                null,
                "system",
                alert.SubjectType,
                alert.SubjectId,
                alert.Detail,
                null,
                cancellationToken,
                actorType: "system");

            await notifier.NotifyAsync(alert, true, cancellationToken);
        }

        // 已恢复但通知失败的事件在后续评估中重试（最多回看 1 小时）。
        var retryResolved = await db.PlatformAlertEvents
            .Where(x => x.State == PlatformAlertStates.Resolved
                        && x.ResolvedAt != null
                        && x.ResolvedAt > now.AddHours(-1)
                        && x.NotifyError != null
                        && x.NotifiedAt != null
                        && x.NotifiedAt < now.AddMinutes(-1))
            .OrderBy(x => x.NotifiedAt)
            .Take(20)
            .ToListAsync(cancellationToken);
        foreach (var alert in retryResolved)
        {
            await notifier.NotifyAsync(alert, true, cancellationToken);
        }

        await RefreshGaugesAsync(db, cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(10, _options.EvaluateSeconds)));
        backgroundHealth.Report("platform-alerts", true, null, HealthValidity);

        do
        {
            try
            {
                await EvaluateOnceAsync(stoppingToken);
                backgroundHealth.Report("platform-alerts", true, null, HealthValidity);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                backgroundHealth.Report("platform-alerts", false, ex.Message, HealthValidity);
                logger.LogError(ex, "平台告警评估失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RefreshGaugesAsync(CardoDbContext db, CancellationToken cancellationToken)
    {
        var open = await db.PlatformAlertEvents
            .AsNoTracking()
            .Where(x => x.State == PlatformAlertStates.Firing)
            .GroupBy(x => x.Severity)
            .Select(x => new { Severity = x.Key, Count = x.Count() })
            .ToListAsync(cancellationToken);

        metrics.SetGauge(
            "cardo_platform_alerts_open",
            "Open platform observability alerts",
            open.FirstOrDefault(x => x.Severity == PlatformAlertSeverities.Critical)?.Count ?? 0,
            ("severity", PlatformAlertSeverities.Critical));
        metrics.SetGauge(
            "cardo_platform_alerts_open",
            "Open platform observability alerts",
            open.FirstOrDefault(x => x.Severity == PlatformAlertSeverities.Warning)?.Count ?? 0,
            ("severity", PlatformAlertSeverities.Warning));
        metrics.SetGauge(
            "cardo_platform_alerts_open",
            "Open platform observability alerts",
            open.FirstOrDefault(x => x.Severity == PlatformAlertSeverities.Info)?.Count ?? 0,
            ("severity", PlatformAlertSeverities.Info));
    }

    private static string Key(PlatformAlertEvent alert)
        => alert.Kind + "|" + alert.SubjectType + "|" + alert.SubjectId;

    private static string Key(PlatformAlertCandidate candidate)
        => candidate.Kind + "|" + candidate.SubjectType + "|" + candidate.SubjectId;
}
