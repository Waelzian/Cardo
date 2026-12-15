using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.RealtimeMap.Geo;

/// <summary>
/// 启动时加载 GeoIP 文件。默认关闭；显式启用后数据缺失会阻止控制面启动，
/// 避免大屏静默回退到默认坐标。
/// </summary>
public sealed class GeoIpWarmupService(
    GeoIpResolver resolver,
    IOptions<RealtimeMapOptions> options,
    ILogger<GeoIpWarmupService> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled || !options.Value.GeoIp.Enabled)
        {
            return Task.CompletedTask;
        }

        try
        {
            resolver.Load();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "GeoIP 启动加载失败。");
            throw new InvalidOperationException(
                "GeoIP 已启用但加载失败；请检查 Observability:RealtimeMap 的数据目录与文件。",
                ex);
        }

        var status = resolver.GetStatus();

        if (!status.Available)
        {
            throw new InvalidOperationException(
                $"GeoIP 已启用但数据不可用：{status.Error}。"
                + "请准备 GeoLite2-City.mmdb / ip2region.xdb，或关闭 Observability:RealtimeMap:GeoIp:Enabled。");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
