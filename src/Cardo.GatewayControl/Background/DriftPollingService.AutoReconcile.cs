using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Platform.Observability;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

public sealed partial class DriftPollingService
{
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
