using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 每 60 秒对每个无活跃租约的部署读取带 managed-by=cardo 的资源并比较漂移。
/// 默认只写报告并告警，不自动修复。
/// </summary>
public sealed class DriftPollingService(
    IServiceScopeFactory scopeFactory,
    ILogger<DriftPollingService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan PerDeploymentTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan RoundBudget = TimeSpan.FromSeconds(90);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PollAllAsync(stoppingToken);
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
}
