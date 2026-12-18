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
    private const int PageSize = 500;
    private const int MaxScanPages = 20;
    private const int MaxServersPerTick = 200;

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

        // 按最早排队时间排序并分页扫描，只保留在线服务器，避免离线服务器占满前 200 导致在线节点饥饿。
        var serverIds = new List<Guid>(MaxServersPerTick);
        var skip = 0;
        var scannedPages = 0;

        while (serverIds.Count < MaxServersPerTick && scannedPages < MaxScanPages)
        {
            scannedPages++;
            var page = await db.ServerCommands
                .AsNoTracking()
                .Where(x => x.Status == ServerCommandStatuses.Queued)
                .GroupBy(x => x.ServerId)
                .OrderBy(group => group.Min(x => x.RequestedAt))
                .ThenBy(group => group.Key)
                .Select(group => group.Key)
                .Skip(skip)
                .Take(PageSize)
                .ToListAsync(cancellationToken);

            if (page.Count == 0)
            {
                break;
            }

            foreach (var serverId in page)
            {
                if (!hub.IsOnline(serverId))
                {
                    continue;
                }

                serverIds.Add(serverId);
                if (serverIds.Count >= MaxServersPerTick)
                {
                    break;
                }
            }

            if (page.Count < PageSize)
            {
                break;
            }

            skip += page.Count;
        }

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
