using Cardo.GatewayControl.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Cardo.GatewayControl.Background;

/// <summary>每 30 秒回写证书绑定终态与普通发布后的已应用材料版本。</summary>
public sealed class CertificateBindingSyncStatusWorker(
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var status = scope.ServiceProvider.GetRequiredService<CertificateBindingSyncStatusService>();
                await status.ApplyOutcomesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                // 状态回写失败不影响发布队列；下一轮继续。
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
