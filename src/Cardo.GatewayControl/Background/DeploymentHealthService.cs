using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 每 30 秒用 Viewer key 探测 Admin API，记录健康状态、延迟与版本。
/// 不可达/未授权不阻止查看配置，但发布与 reconcile 的预检会阻断。
/// </summary>
public sealed class DeploymentHealthService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<DeploymentHealthService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PerDeploymentTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RoundBudget = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProbeAllAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "部署健康探测失败。");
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

    private async Task ProbeAllAsync(CancellationToken cancellationToken)
    {
        List<GatewayDeployment> deployments;

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            deployments = await db.GatewayDeployments
                .AsNoTracking()
                .Where(x => x.DeletedAt == null)
                .ToListAsync(cancellationToken);
        }

        // 有界并发 + 单部署超时：一个不可达部署不再拖长整轮探测。
        using var round = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        round.CancelAfter(RoundBudget);

        await Parallel.ForEachAsync(
            deployments,
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = round.Token },
            async (deployment, token) =>
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
                var credentials = scope.ServiceProvider.GetRequiredService<DeploymentCredentialStore>();
                var apisix = scope.ServiceProvider.GetRequiredService<IGatewayDataPlane>();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(PerDeploymentTimeout);

                try
                {
                    var keys = await credentials.FindAsync(deployment.Id, timeout.Token);

                    if (keys is null)
                    {
                        await UpdateHealthAsync(
                            db,
                            deployment.Id,
                            DeploymentHealthStatuses.Unauthorized,
                            null,
                            "凭据缺失或无法解密。",
                            deployment.ApisixVersion,
                            timeout.Token);
                        return;
                    }

                    var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
                    var probe = await apisix.ProbeAsync(connection, DataPlaneKey.Viewer, timeout.Token);
                    var status = probe.Reachable
                        ? DeploymentHealthStatuses.Healthy
                        : probe.ErrorKind == ApisixProbeErrorKind.Unauthorized
                            ? DeploymentHealthStatuses.Unauthorized
                            : DeploymentHealthStatuses.Unreachable;

                    // 健康元数据高频写入，走 ExecuteUpdate 避开部署行的 xmin 并发令牌。
                    await UpdateHealthAsync(
                        db,
                        deployment.Id,
                        status,
                        (int)Math.Min(probe.LatencyMs, int.MaxValue),
                        probe.Reachable ? null : probe.Error,
                        string.IsNullOrWhiteSpace(probe.Version) ? deployment.ApisixVersion : probe.Version,
                        timeout.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    logger.LogWarning("部署 {DeploymentId} 健康探测超时，本轮跳过。", deployment.Id);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // 单个部署的凭据解密/数据库异常不能中止整轮探测。
                    logger.LogWarning(ex, "部署 {DeploymentId} 健康探测失败，本轮跳过。", deployment.Id);
                }
            });
    }

    private async Task UpdateHealthAsync(
        CardoDbContext db,
        Guid deploymentId,
        string status,
        int? latencyMs,
        string? error,
        string? version,
        CancellationToken cancellationToken)
        => await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, status)
                    .SetProperty(x => x.LastHealthLatencyMs, latencyMs)
                    .SetProperty(x => x.LastHealthError, error)
                    .SetProperty(x => x.LastHealthAt, clock.UtcNow)
                    .SetProperty(x => x.ApisixVersion, version),
                cancellationToken);
}
