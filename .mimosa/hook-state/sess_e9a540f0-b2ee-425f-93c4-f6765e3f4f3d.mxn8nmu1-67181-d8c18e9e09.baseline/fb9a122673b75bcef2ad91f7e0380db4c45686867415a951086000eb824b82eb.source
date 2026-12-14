using Cardo.GatewayControl.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 启动后与每 60 秒全量同步一次应用商店网关登记，补偿丢失的生命周期事件。
/// 同步失败只记录，等待下一轮。
/// </summary>
public sealed class GatewayAppSyncWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<GatewayAppSyncWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var registration = scope.ServiceProvider.GetRequiredService<GatewayAppRegistrationService>();
                await registration.SyncAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "应用商店网关登记周期同步失败。");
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
}