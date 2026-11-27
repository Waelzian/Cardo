using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Services;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 发布队列：每 2 秒取一个 queued 发布（FOR UPDATE SKIP LOCKED），置 applying 后交给执行器。
/// 进程重启时把心跳超过 90 秒的 applying 发布置 inconsistent，不自动续跑。
/// </summary>
public sealed class ReleaseQueueService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<ReleaseQueueService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(90);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverStaleAsync(stoppingToken);
        var lastStaleCheck = DateTimeOffset.UtcNow;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (DateTimeOffset.UtcNow - lastStaleCheck >= TimeSpan.FromSeconds(60))
                {
                    await RecoverStaleAsync(stoppingToken);
                    lastStaleCheck = DateTimeOffset.UtcNow;
                }

                var executed = await ClaimAndExecuteAsync(stoppingToken);

                if (!executed)
                {
                    await Task.Delay(PollInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "发布队列执行失败，2 秒后重试。");
                await Task.Delay(PollInterval, stoppingToken);
            }
        }
    }

    private async Task<bool> ClaimAndExecuteAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var executor = scope.ServiceProvider.GetRequiredService<ReleaseExecutor>();
        var executorId = $"{Environment.MachineName}:{Environment.ProcessId}";

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var release = await db.GatewayReleases
            .FromSqlRaw("""
                SELECT * FROM gateway.releases
                WHERE status = 'queued'
                ORDER BY created_at
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .OrderBy(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (release is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return false;
        }

        var now = clock.UtcNow;
        release.Status = ReleaseStatuses.Applying;
        release.ExecutorId = executorId;
        release.StartedAt = now;
        release.HeartbeatAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        try
        {
            await executor.ExecuteAsync(release.Id, executorId, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "发布 {ReleaseId} 执行异常；标记为 inconsistent。", release.Id);
            await MarkInconsistentAsync(release.Id, release.DeploymentId, executorId, cancellationToken);
        }

        return true;
    }

    private async Task MarkInconsistentAsync(
        Guid releaseId,
        Guid deploymentId,
        string executorId,
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

        var release = await db.GatewayReleases
            .FirstOrDefaultAsync(x => x.Id == releaseId, cancellationToken);

        if (release is not null && release.Status == ReleaseStatuses.Applying)
        {
            release.Status = ReleaseStatuses.Inconsistent;
            release.FailureSummary = "执行器内部错误，运行状态未知；请重试、回滚或收敛。";
            release.CompletedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.TargetReleaseId, x => x.AppliedReleaseId)
                    .SetProperty(x => x.UpdatedAt, clock.UtcNow),
                cancellationToken);

        var leases = scope.ServiceProvider.GetRequiredService<Stores.ClusterLeaseStore>();
        await leases.ReleaseAsync(deploymentId, executorId, cancellationToken);
    }

    private async Task RecoverStaleAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var cutoff = clock.UtcNow - StaleAfter;

        var stale = await db.GatewayReleases
            .Where(x => x.Status == ReleaseStatuses.Applying
                        && (x.HeartbeatAt == null || x.HeartbeatAt < cutoff))
            .ToListAsync(cancellationToken);

        if (stale.Count == 0)
        {
            return;
        }

        foreach (var release in stale)
        {
            release.Status = ReleaseStatuses.Inconsistent;
            release.FailureSummary = "执行实例已停止，发布状态未知；请重试、回滚或收敛。";
            release.CompletedAt = clock.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var deploymentId in stale.Select(x => x.DeploymentId).Distinct())
        {
            await db.GatewayDeployments
                .Where(x => x.Id == deploymentId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.TargetReleaseId, x => x.AppliedReleaseId)
                        .SetProperty(x => x.UpdatedAt, clock.UtcNow),
                    cancellationToken);
        }

        logger.LogWarning("stale 恢复：{Count} 个 applying 发布被标记为 inconsistent。", stale.Count);
    }
}
