using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.RealtimeMap.Geo;

/// <summary>启动时加载 GeoIP 文件；缺失或损坏只告警，不阻止控制面启动。</summary>
public sealed class GeoIpWarmupService(
    GeoIpResolver resolver,
    IOptions<RealtimeMapOptions> options,
    ILogger<GeoIpWarmupService> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return Task.CompletedTask;
        }

        try
        {
            resolver.Load();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "GeoIP 启动加载失败；大屏将显示数据未就绪。");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
