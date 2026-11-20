using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Mc609.Gateway.Services;

/// <summary>
/// 宿主启动时补种阶段 4 配置基线：publishes 为空且 pointer 存在时，
/// 把当前管理状态快照成 adopted 记录。幂等；失败不阻塞启动，下次启动重试。
/// </summary>
public sealed class GatewayBaselineSeeder(
    IServiceScopeFactory scopeFactory,
    ILogger<GatewayBaselineSeeder> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var publishService = scope.ServiceProvider.GetRequiredService<GatewayPublishService>();
            await publishService.SeedBaselineIfMissingAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // 停机时被取消：下次启动重试。
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "种子阶段 4 配置基线失败，发布前会自动重试；不影响平台启动。");
        }
    }
}
