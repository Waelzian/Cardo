using Microsoft.Extensions.Primitives;
using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// 一次发布快照对应的 YARP 配置实例。Version 与 pointer 版本一致，
/// 供 IConfigChangeListener 识别实际生效的是哪一版。
/// </summary>
public sealed class GatewayProxyConfig : IProxyConfig
{
    private readonly CancellationTokenSource _changeSource = new();

    public GatewayProxyConfig(
        long version,
        IReadOnlyList<RouteConfig> routes,
        IReadOnlyList<ClusterConfig> clusters)
    {
        Version = version;
        Routes = routes;
        Clusters = clusters;
        ChangeToken = new CancellationChangeToken(_changeSource.Token);
    }

    public long Version { get; }

    public IReadOnlyList<RouteConfig> Routes { get; }

    public IReadOnlyList<ClusterConfig> Clusters { get; }

    public IChangeToken ChangeToken { get; }

    public string RevisionId => Version.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static GatewayProxyConfig Empty(long version = 0)
        => new(version, [], []);

    /// <summary>被新配置替换时触发，YARP 收到后重新加载。</summary>
    public void SignalChange()
    {
        if (!_changeSource.IsCancellationRequested)
        {
            _changeSource.Cancel();
        }
    }
}
