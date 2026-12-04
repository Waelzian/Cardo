using Cardo.Data;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 周期扫描处于 queued 的命令，并在代理在线时补发。
/// 不再只依赖代理 Hello 触发一次，避免离线期间累积的命令长期滞留。
/// </summary>
public sealed class ServerCommandPumpService(
    IServiceScopeFactory scopeFactory,
    ServerAgentSessionHub hub,
    ILogger<ServerCommandPumpService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await PumpAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "命令补发任务执行失败。");
            }
        }
    }

    private async Task PumpAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

        // 按最早排队时间排序，保证拥挤时先服务等待最久的服务器，避免固定前 200 台长期饥饿。
        var serverIds = await db.ServerCommands
            .AsNoTracking()
            .Where(x => x.Status == ServerCommandStatuses.Queued)
            .GroupBy(x => x.ServerId)
            .OrderBy(group => group.Min(x => x.RequestedAt))
            .Select(group => group.Key)
            .Take(200)
            .ToListAsync(cancellationToken);

        if (serverIds.Count == 0)
        {
            return;
        }

        var dispatcher = scope.ServiceProvider.GetRequiredService<ServerCommandDispatcher>();

        foreach (var serverId in serverIds)
        {
            if (!hub.IsOnline(serverId))
            {
                continue;
            }

            await dispatcher.DispatchQueuedAsync(serverId, cancellationToken);
        }
    }
}
