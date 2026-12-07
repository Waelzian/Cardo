using System.Threading.Channels;
using Cardo.Data;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 凭据同步：撤销时立即入队，并每 20 秒扫描过期凭据；为每个部署合并成一次
/// credential_sync 系统发布，保证撤销与过期在 60 秒内从数据面消失。
/// </summary>
public sealed class CredentialSyncService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<CredentialSyncService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);
    private readonly Channel<Guid> _queue = Channel.CreateUnbounded<Guid>();

    public void Notify(Guid deploymentId) => _queue.Writer.TryWrite(deploymentId);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var deploymentIds = new HashSet<Guid>();

                while (_queue.Reader.TryRead(out var queued))
                {
                    deploymentIds.Add(queued);
                }

                foreach (var id in await ScanAsync(stoppingToken))
                {
                    deploymentIds.Add(id);
                }

                foreach (var deploymentId in deploymentIds)
                {
                    try
                    {
                        using var scope = scopeFactory.CreateScope();
                        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

                        if (await IsBackingOffAsync(db, deploymentId, stoppingToken))
                        {
                            continue;
                        }

                        var sync = scope.ServiceProvider
                            .GetRequiredService<Services.CredentialSyncReleaseService>();

                        var releaseId = await sync.TryCreateAsync(deploymentId, stoppingToken);

                        if (releaseId is not null)
                        {
                            logger.LogInformation(
                                "部署 {DeploymentId} 已创建凭据同步发布 {ReleaseId}。",
                                deploymentId,
                                releaseId);
                        }
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        // 单个部署失败不能丢弃本轮其余通知，20 秒扫描会兜底重试。
                        logger.LogWarning(ex, "部署 {DeploymentId} 凭据同步失败，本轮跳过。", deploymentId);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "凭据同步失败，将在下一轮重试。");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// APISIX 不可达时同一凭据会一直命中扫描；按连续失败次数指数退避（60 秒起，上限 5 分钟），
    /// 避免每次轮询都新增发布与快照。部署健康恢复后立即重试，撤销延迟仍由健康轮询兜底。
    /// </summary>
    private async Task<bool> IsBackingOffAsync(
        CardoDbContext db,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var health = await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .Select(x => x.LastHealthStatus)
            .FirstOrDefaultAsync(cancellationToken);

        if (health == Data.Entities.DeploymentHealthStatuses.Healthy)
        {
            return false;
        }

        var recent = await db.GatewayReleases
            .Where(x => x.DeploymentId == deploymentId && x.Source == Data.Entities.SnapshotSources.CredentialSync)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Status, x.CreatedAt, x.CompletedAt })
            .FirstOrDefaultAsync(cancellationToken);

        if (recent is null
            || recent.Status is Data.Entities.ReleaseStatuses.Converged
                or Data.Entities.ReleaseStatuses.Queued
                or Data.Entities.ReleaseStatuses.Applying)
        {
            return false;
        }

        var lastConvergedAt = await db.GatewayReleases
            .Where(x => x.DeploymentId == deploymentId
                        && x.Source == Data.Entities.SnapshotSources.CredentialSync
                        && x.Status == Data.Entities.ReleaseStatuses.Converged)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => (DateTimeOffset?)x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var failures = await db.GatewayReleases.CountAsync(
            x => x.DeploymentId == deploymentId
                 && x.Source == Data.Entities.SnapshotSources.CredentialSync
                 && x.Status != Data.Entities.ReleaseStatuses.Converged
                 && (lastConvergedAt == null || x.CreatedAt > lastConvergedAt),
            cancellationToken);

        var backoff = TimeSpan.FromSeconds(Math.Min(60 * Math.Pow(2, Math.Min(failures, 4)), MaxBackoff.TotalSeconds));
        var since = recent.CompletedAt ?? recent.CreatedAt;
        return clock.UtcNow - since < backoff;
    }

    private async Task<IReadOnlyList<Guid>> ScanAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

        var now = clock.UtcNow;

        // 通知可能因活跃发布被丢弃，扫描必须能独立发现停用消费者/分组。
        var disabledConsumers = await db.GatewayConsumers
            .Where(x => !x.Enabled)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var disabledGroupConsumers = await db.GatewayConsumers
            .Where(x => x.ConsumerGroupId != null
                        && db.GatewayConsumerGroups.Any(
                            g => g.Id == x.ConsumerGroupId && !g.Enabled))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var invalidConsumers = disabledConsumers
            .Concat(disabledGroupConsumers)
            .Distinct()
            .ToList();

        return await db.GatewayConsumerCredentials
            .Where(x => (x.RevokedAt != null
                         || (x.ExpiresAt != null && x.ExpiresAt <= now)
                         || invalidConsumers.Contains(x.ConsumerId))
                        && db.GatewayConsumers.Any(c => c.Id == x.ConsumerId))
            .Select(x => db.GatewayConsumers
                .Where(c => c.Id == x.ConsumerId)
                .Select(c => c.DeploymentId)
                .First())
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}
