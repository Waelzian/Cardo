using Cardo.Platform.Health;
using Cardo.ServerControl.Stores;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

/// <summary>把会话心跳批量写入 server_agents，决定节点在线状态；与遥测存储写入完全隔离。</summary>
public sealed class ServerAgentPresenceWorker(
    ServerAgentPresenceBuffer buffer,
    IServiceScopeFactory scopeFactory,
    BackgroundServiceHealthRegistry backgroundHealth,
    ILogger<ServerAgentPresenceWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan HealthValidity = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        backgroundHealth.Report("server-agent-presence", true, null, HealthValidity);

        do
        {
            try
            {
                await FlushAsync(stoppingToken);
                backgroundHealth.Report("server-agent-presence", true, null, HealthValidity);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                backgroundHealth.Report("server-agent-presence", false, ex.Message, HealthValidity);
                logger.LogError(ex, "批量写入代理会话心跳失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        var beats = buffer.Drain();
        if (beats.Count == 0)
        {
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var runtime = scope.ServiceProvider.GetRequiredService<ServerAgentRuntimeStore>();
            await runtime.UpsertHeartbeatsAsync(beats, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            buffer.Merge(beats);
            throw;
        }
    }
}
