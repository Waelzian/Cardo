using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Platform.Observability;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 每 60 秒对每个无活跃租约的部署读取带 managed-by=cardo 的资源并比较漂移。
/// managed 部署可开启自动收敛：存在 open 漂移且冷却已过时按目标发布 reconcile；
/// external 永不自动收敛。自动收敛失败写审计并计入指标，由平台告警负责提醒。
/// </summary>
public sealed class DriftPollingService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    CardoMetrics metrics,
    ILogger<DriftPollingService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PerDeploymentTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan RoundBudget = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan AutoReconcileTimeout = TimeSpan.FromSeconds(180);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await MarkStaleRunsAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PollAllAsync(stoppingToken);
                await AutoReconcileAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "漂移轮询失败。");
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

    private async Task MarkStaleRunsAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            var now = clock.UtcNow;

            await db.ReconcileRuns
                .Where(x => x.Status == ReconcileRunStatuses.Running
                            && x.StartedAt < now.AddMinutes(-30))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, ReconcileRunStatuses.Failed)
                        .SetProperty(x => x.ErrorSummary, "进程中断，运行记录已标记为失败。")
                        .SetProperty(x => x.CompletedAt, now),
                    cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "清理中断的 reconcile 运行记录失败。");
        }
    }

    private async Task PollAllAsync(CancellationToken cancellationToken)
    {
        List<Guid> deploymentIds;

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            deploymentIds = await db.GatewayDeployments
                .Where(x => x.DeletedAt == null)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        // 有界并发 + 单部署超时：不可达部署不再拖长整轮漂移轮询。
        using var round = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        round.CancelAfter(RoundBudget);

        await Parallel.ForEachAsync(
            deploymentIds,
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = round.Token },
            async (deploymentId, token) =>
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(PerDeploymentTimeout);

                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var leases = scope.ServiceProvider.GetRequiredService<ClusterLeaseStore>();

                    if (await leases.IsHeldAsync(deploymentId, timeout.Token))
                    {
                        return;
                    }

                    var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
                    var hasActiveRelease = await db.GatewayReleases.AnyAsync(
                        x => x.DeploymentId == deploymentId
                             && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                        timeout.Token);

                    if (hasActiveRelease)
                    {
                        return;
                    }

                    var drift = scope.ServiceProvider.GetRequiredService<DriftService>();
                    await drift.PollAsync(deploymentId, timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning("部署 {DeploymentId} 漂移轮询超时，本轮跳过。", deploymentId);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "部署 {DeploymentId} 漂移轮询失败。", deploymentId);
                }
            });
    }

    private async Task AutoReconcileAsync(CancellationToken cancellationToken)
    {
        List<AutoReconcileCandidate> candidates;

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            var now = clock.UtcNow;

            candidates = await db.GatewayDeployments
                .AsNoTracking()
                .Where(x => x.DeletedAt == null
                            && x.Kind == GatewayKinds.Managed
                            && x.AutoReconcileEnabled)
                .Select(x => new AutoReconcileCandidate(
                    x.Id,
                    x.Name,
                    x.AutoReconcileCooldownMinutes,
                    x.LastAutoReconcileAt))
                .ToListAsync(cancellationToken);

            if (candidates.Count == 0)
            {
                return;
            }

            var openDrifts = await db.DriftReports
                .AsNoTracking()
                .Where(x => x.Status == DriftReportStatuses.Open)
                .Select(x => new { x.Id, x.DeploymentId, x.DetectedAt })
                .ToListAsync(cancellationToken);

            var driftByDeployment = openDrifts
                .GroupBy(x => x.DeploymentId)
                .ToDictionary(
                    x => x.Key,
                    x => x.OrderBy(y => y.DetectedAt).First());

            candidates = candidates
                .Where(x => driftByDeployment.ContainsKey(x.Id)
                            && (x.LastAutoReconcileAt is null
                                || now - x.LastAutoReconcileAt.Value
                                >= TimeSpan.FromMinutes(x.CooldownMinutes)))
                .ToList();

            if (candidates.Count == 0)
            {
                return;
            }

            foreach (var candidate in candidates)
            {
                candidate.DriftReportId = driftByDeployment[candidate.Id].Id;
            }
        }

        await Parallel.ForEachAsync(
            candidates,
            new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = cancellationToken },
            async (candidate, token) =>
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(AutoReconcileTimeout);

                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
                    var leases = scope.ServiceProvider.GetRequiredService<ClusterLeaseStore>();

                    if (await leases.IsHeldAsync(candidate.Id, timeout.Token))
                    {
                        return;
                    }

                    var hasActiveRelease = await db.GatewayReleases.AnyAsync(
                        x => x.DeploymentId == candidate.Id
                             && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                        timeout.Token);

                    if (hasActiveRelease)
                    {
                        return;
                    }

                    var now = clock.UtcNow;

                    // 先落冷却时间，失败或进程中断都不会在同一分钟内反复尝试。
                    await db.GatewayDeployments
                        .Where(x => x.Id == candidate.Id)
                        .ExecuteUpdateAsync(
                            setters => setters
                                .SetProperty(x => x.LastAutoReconcileAt, now)
                                .SetProperty(x => x.UpdatedAt, now),
                            token);

                    var reconcile = scope.ServiceProvider.GetRequiredService<ReconcileService>();
                    var run = await reconcile.ReconcileAsync(
                        candidate.Id,
                        new Actor(null, "system", null),
                        timeout.Token);

                    var success = run.Status == ReconcileRunStatuses.Converged;
                    var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();

                    await audit.WriteAsync(
                        success
                            ? "gateway.deployment.auto_reconciled"
                            : "gateway.deployment.auto_reconcile_failed",
                        null,
                        "system",
                        "gateway_deployment",
                        candidate.Id.ToString(),
                        JsonSerializer.Serialize(new
                        {
                            run_id = run.Id,
                            drift_report_id = candidate.DriftReportId,
                            status = run.Status,
                            error = run.ErrorSummary,
                        }),
                        null,
                        token,
                        actorType: "system",
                        result: success ? "success" : "failure");

                    metrics.Increment(
                        "cardo_gateway_auto_reconciles_total",
                        "Automatic drift reconciles",
                        ("result", success ? "success" : "failure"));

                    if (!success)
                    {
                        logger.LogWarning(
                            "部署 {DeploymentId} 自动收敛未完成：{Status} {Error}",
                            candidate.Id,
                            run.Status,
                            run.ErrorSummary);
                    }
                }
                catch (BusinessErrorException ex)
                {
                    await WriteFailureAsync(candidate, ex.Code, ex.Message, cancellationToken);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    await WriteFailureAsync(candidate, "auto_reconcile_timeout", "自动收敛超时。", cancellationToken);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "部署 {DeploymentId} 自动收敛失败。", candidate.Id);
                    await WriteFailureAsync(candidate, "auto_reconcile_failed", "自动收敛失败。", cancellationToken);
                }
            });
    }

    private async Task WriteFailureAsync(
        AutoReconcileCandidate candidate,
        string code,
        string message,
        CancellationToken cancellationToken)
    {
        metrics.Increment(
            "cardo_gateway_auto_reconciles_total",
            "Automatic drift reconciles",
            ("result", "failure"));

        try
        {
            using var scope = scopeFactory.CreateScope();
            var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();

            await audit.WriteAsync(
                "gateway.deployment.auto_reconcile_failed",
                null,
                "system",
                "gateway_deployment",
                candidate.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    drift_report_id = candidate.DriftReportId,
                    code,
                    message,
                }),
                null,
                cancellationToken,
                actorType: "system",
                result: "failure");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "写入自动收敛失败审计时出错：{DeploymentId}", candidate.Id);
        }
    }

    private sealed class AutoReconcileCandidate(
        Guid id,
        string name,
        int cooldownMinutes,
        DateTimeOffset? lastAutoReconcileAt)
    {
        public Guid Id { get; } = id;

        public string Name { get; } = name;

        public int CooldownMinutes { get; } = Math.Clamp(cooldownMinutes, 1, 1440);

        public DateTimeOffset? LastAutoReconcileAt { get; } = lastAutoReconcileAt;

        public Guid? DriftReportId { get; set; }
    }
}
