using System.Collections.Concurrent;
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

    // 在途发布任务：用于记录异常和停机等待，避免 Task.Run 异常被静默丢弃。
    private readonly ConcurrentDictionary<Task, byte> _running = new();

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

                (Guid ReleaseId, Guid DeploymentId, string ExecutorId)? claimed;
                try
                {
                    claimed = await ClaimAsync(stoppingToken);
                }
                catch
                {
                    // 领取失败不能泄漏并发槽，否则连续数据库错误会让队列永久停滞。
                    _slots.Release();
                    throw;
                }

                if (claimed is null)
                {
                    _slots.Release();
                    await Task.Delay(PollInterval, stoppingToken);
                    continue;
                }

                var (releaseId, deploymentId, executorId) = claimed.Value;
                var task = Task.Run(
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

                _running.TryAdd(task, 0);
                _ = task.ContinueWith(
                    completed =>
                    {
                        _running.TryRemove(completed, out _);
                        if (completed.IsFaulted)
                        {
                            logger.LogError(
                                completed.Exception,
                                "发布 {ReleaseId} 执行任务异常退出，且未能写回状态。",
                                releaseId);
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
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

    /// <summary>停机时等待在途发布结束，避免进程退出把发布留在 applying 状态。</summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        var running = _running.Keys.ToArray();
        if (running.Length == 0)
        {
            return;
        }

        try
        {
            await Task.WhenAll(running).WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("停机等待超时：仍有 {Count} 个发布执行未结束。", running.Length);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "停机等待发布执行时出错。");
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

        // 事务级咨询锁按 deployment_id 串行化领取：多控制面实例并发时，
        // 同一部署最多只会有一条发布进入 applying，另一实例重查后放弃本次领取。
        await AcquireDeploymentLockAsync(db, release.DeploymentId, cancellationToken);
        await db.Entry(release).ReloadAsync(cancellationToken);

        if (release.Status != ReleaseStatuses.Queued
            || await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == release.DeploymentId
                     && x.Status == ReleaseStatuses.Applying
                     && x.Id != release.Id,
                cancellationToken))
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

    /// <summary>
    /// 取事务级 PostgreSQL 咨询锁（提交/回滚自动释放）。键取 deployment_id 的哈希，
    /// 哈希碰撞只会带来额外串行，不影响正确性。
    /// </summary>
    private static Task AcquireDeploymentLockAsync(
        CardoDbContext db,
        Guid deploymentId,
        CancellationToken cancellationToken)
        => db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtext('cardo.gateway.release:' || {0}::text))",
            new object[] { deploymentId },
            cancellationToken);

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
