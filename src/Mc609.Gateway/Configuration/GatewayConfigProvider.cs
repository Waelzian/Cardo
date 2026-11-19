using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// YARP 配置提供器。运行时只持有编译快照转换出的配置实例；
/// GetConfig 可被多次并发调用，更新时替换引用并触发旧实例的 ChangeToken。
/// </summary>
public sealed class GatewayConfigProvider : IProxyConfigProvider
{
    private readonly object _gate = new();
    private GatewayProxyConfig _current = GatewayProxyConfig.Empty();

    public long Version
    {
        get
        {
            lock (_gate)
            {
                return _current.Version;
            }
        }
    }

    public bool HasLoaded { get; private set; }

    public IProxyConfig GetConfig()
    {
        lock (_gate)
        {
            return _current;
        }
    }

    public void Update(GatewayProxyConfig config)
    {
        GatewayProxyConfig previous;
        lock (_gate)
        {
            previous = _current;
            _current = config;
            HasLoaded = true;
        }

        // 先替换引用再触发旧 token，避免 YARP 在回调里再次读到旧配置。
        previous.SignalChange();
    }
}
