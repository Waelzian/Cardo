using System.Threading.Channels;
using Cardo.Data;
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
    ILogger<CredentialSyncService> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(20);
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
                    using var scope = scopeFactory.CreateScope();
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

    private async Task<IReadOnlyList<Guid>> ScanAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

        var now = DateTimeOffset.UtcNow;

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
