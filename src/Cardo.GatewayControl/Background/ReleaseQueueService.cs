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
/// 发布队列：按部署并发领取 queued 发布（FOR UPDATE SKIP LOCKED），同一部署只允许一个 applying；
/// 全局并发上限 4，单个部署卡住不再阻塞其他部署。进程重启时把心跳超过 90 秒的 applying
/// 发布置 inconsistent，不自动续跑。
/// </summary>
public sealed class ReleaseQueueService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<ReleaseQueueService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(90);
    private const int MaxConcurrentReleases = 4;

    private readonly SemaphoreSlim _slots = new(MaxConcurrentReleases, MaxConcurrentReleases);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverStaleAsync(stoppingToken);
        var lastStaleCheck = clock.UtcNow;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (clock.UtcNow - lastStaleCheck >= TimeSpan.FromSeconds(60))
                {
                    await RecoverStaleAsync(stoppingToken);
                    lastStaleCheck = clock.UtcNow;
                }

                await _slots.WaitAsync(stoppingToken);
                var claimed = await ClaimAsync(stoppingToken);

                if (claimed is null)
                {
                    _slots.Release();
                    await Task.Delay(PollInterval, stoppingToken);
                    continue;
                }

                var (releaseId, deploymentId, executorId) = claimed.Value;
                _ = Task.Run(
                    async () =>
                    {
                        try
                        {
                            await ExecuteReleaseAsync(releaseId, deploymentId, executorId);
                        }
                        finally
                        {
                            _slots.Release();
                        }
                    },
                    CancellationToken.None);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "发布队列领取失败，2 秒后重试。");
                await Task.Delay(PollInterval, stoppingToken);
            }
        }
    }

    private async Task<(Guid ReleaseId, Guid DeploymentId, string ExecutorId)?> ClaimAsync(
        CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var candidates = await db.GatewayReleases
            .FromSqlRaw("""
                SELECT * FROM gateway.releases r
                WHERE r.status = 'queued'
                  AND NOT EXISTS (
                      SELECT 1 FROM gateway.releases a
                      WHERE a.deployment_id = r.deployment_id AND a.status = 'applying')
                ORDER BY r.created_at
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        var release = candidates.FirstOrDefault();

        if (release is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var now = clock.UtcNow;
        var executorId = $"{Environment.MachineName}:{Environment.ProcessId}:{release.Id:N}";
        release.Status = ReleaseStatuses.Applying;
        release.ExecutorId = executorId;
        release.StartedAt = now;
        release.HeartbeatAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (release.Id, release.DeploymentId, executorId);
    }

    private async Task ExecuteReleaseAsync(Guid releaseId, Guid deploymentId, string executorId)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var executor = scope.ServiceProvider.GetRequiredService<ReleaseExecutor>();
            await executor.ExecuteAsync(releaseId, executorId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "发布 {ReleaseId} 执行异常；标记为 inconsistent。", releaseId);
            await MarkInconsistentAsync(releaseId, deploymentId, executorId);
        }
    }

    private async Task MarkInconsistentAsync(
        Guid releaseId,
        Guid deploymentId,
        string executorId)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

        var release = await db.GatewayReleases
            .FirstOrDefaultAsync(x => x.Id == releaseId);

        if (release is not null && release.Status == ReleaseStatuses.Applying)
        {
            release.Status = ReleaseStatuses.Inconsistent;
            release.FailureSummary = "执行器内部错误，运行状态未知；请重试、回滚或收敛。";
            release.CompletedAt = clock.UtcNow;
            await db.SaveChangesAsync();
        }

        await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.TargetReleaseId, x => x.AppliedReleaseId)
                    .SetProperty(x => x.UpdatedAt, clock.UtcNow));

        var leases = scope.ServiceProvider.GetRequiredService<Stores.ClusterLeaseStore>();
        await leases.ReleaseAsync(deploymentId, executorId, CancellationToken.None);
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
