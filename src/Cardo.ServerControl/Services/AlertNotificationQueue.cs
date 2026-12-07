using System.Threading.Channels;
using Cardo.Data;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

/// <summary>一条待投递的告警通知；只携带 ID，worker 自行加载最新状态。</summary>
public sealed record AlertNotificationWork(Guid AlertId, Guid RuleId, Guid ServerId, bool Resolved);

/// <summary>
/// 有界通知队列：评估只入队，SMTP/webhook 由独立 worker 串行投递。
/// 队列满时阻塞等待而不是丢弃，确保每条告警都有投递机会。
/// </summary>
public sealed class AlertNotificationQueue
{
    private readonly Channel<AlertNotificationWork> _channel =
        Channel.CreateBounded<AlertNotificationWork>(new BoundedChannelOptions(1024)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });

    public ChannelReader<AlertNotificationWork> Reader => _channel.Reader;

    /// <summary>等待队列空位后入队；仅在确认写入后返回。</summary>
    public ValueTask EnqueueAsync(
        AlertNotificationWork work,
        CancellationToken cancellationToken)
        => _channel.Writer.WriteAsync(work, cancellationToken);
}

/// <summary>告警通知投递：单 worker 串行发送，失败清空 LastNotifiedAt 让下一轮评估重试。</summary>
public sealed class AlertNotificationWorker(
    AlertNotificationQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<AlertNotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var work in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await DeliverAsync(work, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "投递告警通知失败：alert={AlertId}", work.AlertId);
            }
        }
    }

    private async Task DeliverAsync(AlertNotificationWork work, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var notifier = scope.ServiceProvider.GetRequiredService<AlertNotificationService>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        var alert = await db.AlertEvents.FirstOrDefaultAsync(x => x.Id == work.AlertId, cancellationToken);
        var rule = await db.AlertRules.AsNoTracking().FirstOrDefaultAsync(x => x.Id == work.RuleId, cancellationToken);
        var server = await db.Servers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == work.ServerId, cancellationToken);

        if (alert is null || rule is null || server is null)
        {
            return;
        }

        try
        {
            var result = await notifier.SendAsync(rule, alert, server, work.Resolved, cancellationToken);

            if (result.Attempted && !result.Delivered)
            {
                alert.NotifyError = Trim(result.Error, 512);
                alert.LastNotifiedAt = null;
            }
            else
            {
                alert.NotifyError = null;
                alert.LastNotifiedAt = clock.UtcNow;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            alert.NotifyError = Trim(ex.Message, 512);
            alert.LastNotifiedAt = null;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? Trim(string? value, int max)
        => string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max];
}
