using Mc609.Gateway.Stores;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// 启动时加载一次 pointer 快照，之后只轮询 pointer.version。
/// 单实例保存路径提交后主动 reload；阶段 8 多实例直接复用本轮询，不需要广播。
/// </summary>
public sealed class GatewaySnapshotPollingService(
    GatewayRuntimeReloader reloader,
    GatewayPublishedPointerStore pointer,
    GatewayConfigProvider provider,
    GatewayConfigurationStatus status,
    IOptions<GatewayRuntimeOptions> options,
    ILogger<GatewaySnapshotPollingService> logger) : BackgroundService
{
    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await reloader.ReloadIfChangedAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 数据库不可用时以空配置启动，平台控制台仍可用；
            // 状态标记 failed，避免控制台把“未加载”误报成“已生效”。
            logger.LogError(ex, "启动时加载网关配置失败，网关以空配置启动。");

            long version = 0;
            try
            {
                version = await pointer.ReadVersionAsync(CancellationToken.None);
            }
            catch (Exception inner) when (inner is not OperationCanceledException)
            {
                // pointer 也读不到（数据库整体不可用），按版本 0 记失败。
            }

            status.Expect(version);
            status.MarkFailed(version, GatewayErrorText.Describe(ex));
        }

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.PollInterval);

        while (await WaitAsync(timer, stoppingToken))
        {
            try
            {
                var version = await pointer.ReadVersionAsync(stoppingToken);
                if (version != provider.Version)
                {
                    await reloader.ReloadIfChangedAsync(stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "轮询网关配置版本失败。");
            }
        }
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
