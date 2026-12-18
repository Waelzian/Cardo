using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.Apps.Services;

/// <summary>后台泵：审批过期、操作超时、排队补发。</summary>
public sealed class AppDeploymentPumpService(
    IServiceScopeFactory scopeFactory,
    ILogger<AppDeploymentPumpService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<AppDeploymentDispatcher>();
                await dispatcher.ExpireApprovalsAsync(stoppingToken);
                await dispatcher.TimeoutRunningAsync(stoppingToken);
                await dispatcher.TimeoutQueuedAsync(stoppingToken);
                await dispatcher.DispatchQueuedAsync(null, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "应用部署后台泵执行失败。");
            }
        }
    }
}
