using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.Host.PanelAuth;

/// <summary>清理过期或已撤销超过一天的面板会话，避免控制面库无限增长。</summary>
public sealed class PanelSessionCleanupService(
    IServiceScopeFactory scopeFactory,
    ILogger<PanelSessionCleanupService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var store = scope.ServiceProvider.GetRequiredService<PanelSessionStore>();
                var deleted = await store.DeleteExpiredAsync(
                    DateTimeOffset.UtcNow.AddDays(-1),
                    stoppingToken);

                if (deleted > 0)
                {
                    logger.LogInformation("清理过期面板会话 {Count} 条。", deleted);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "清理过期面板会话失败。");
            }

            try
            {
                await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
