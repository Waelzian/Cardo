using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// 把 YARP 的加载结果写回实例本地状态。只有 ConfigurationApplied 才代表
/// 该 pointer 版本真正生效；加载失败不改变管理数据。
/// </summary>
public sealed class GatewayConfigChangeListener(
    GatewayConfigurationStatus status,
    ILogger<GatewayConfigChangeListener> logger) : IConfigChangeListener
{
    public void ConfigurationLoadingFailed(IProxyConfigProvider configProvider, Exception exception)
    {
        var version = configProvider is GatewayConfigProvider provider ? provider.Version : status.DesiredVersion;
        status.MarkFailed(version, Safe(exception));
        logger.LogError(exception, "YARP 加载网关配置失败，版本 {Version}。", version);
    }

    public void ConfigurationLoaded(IReadOnlyList<IProxyConfig> proxyConfigs)
    {
        // 加载成功只是中间态，等 ConfigurationApplied 再报告生效。
    }

    public void ConfigurationApplyingFailed(IReadOnlyList<IProxyConfig> proxyConfigs, Exception exception)
    {
        var version = FindVersion(proxyConfigs);
        status.MarkFailed(version, Safe(exception));
        logger.LogError(exception, "YARP 应用网关配置失败，版本 {Version}。", version);
    }

    public void ConfigurationApplied(IReadOnlyList<IProxyConfig> proxyConfigs)
    {
        var version = FindVersion(proxyConfigs);
        status.MarkApplied(version);
        logger.LogInformation("YARP 已应用网关配置，版本 {Version}。", version);
    }

    private static long FindVersion(IReadOnlyList<IProxyConfig> configs)
        => configs.OfType<GatewayProxyConfig>().Select(x => x.Version).DefaultIfEmpty(0).Max();

    /// <summary>只保留可操作摘要，不把堆栈、连接串或内部异常文本带出。</summary>
    private static string Safe(Exception exception)
    {
        var message = GatewayErrorText.Describe(exception);
        return message.Length <= 500 ? message : message[..500];
    }
}
