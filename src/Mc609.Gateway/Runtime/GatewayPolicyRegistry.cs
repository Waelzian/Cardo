namespace Mc609.Gateway.Runtime;

/// <summary>
/// 策略指纹到强类型策略的注册表。重载时先更新注册表再更新 YARP 配置；
/// 旧端点仍可能持有上一代指纹（YARP 加载失败时更久），因此保留最近两代，
/// 只清理更早的条目。
/// </summary>
public sealed class GatewayPolicyRegistry
{
    private readonly object _gate = new();
    private Dictionary<string, Entry> _policies = new(StringComparer.Ordinal);
    private int _generation;

    public bool TryGet(string fingerprint, out GatewayRoutePolicy policy)
    {
        lock (_gate)
        {
            if (_policies.TryGetValue(fingerprint, out var entry))
            {
                policy = entry.Policy;
                return true;
            }
        }

        policy = null!;
        return false;
    }

    public void Update(IReadOnlyDictionary<string, GatewayRoutePolicy> policies)
    {
        lock (_gate)
        {
            _generation++;
            var next = new Dictionary<string, Entry>(StringComparer.Ordinal);

            // 保留最近两代仍被在途端点引用的策略：registry 推进后 YARP 可能
            // 加载失败并停在旧端点上，连续两次重载才会淘汰到更早的代次。
            foreach (var (fingerprint, entry) in _policies)
            {
                if (entry.Generation >= _generation - 2)
                {
                    next[fingerprint] = entry;
                }
            }

            foreach (var (fingerprint, policy) in policies)
            {
                next[fingerprint] = new Entry(policy, _generation);
            }

            _policies = next;
        }
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _policies.Count;
            }
        }
    }

    private readonly record struct Entry(GatewayRoutePolicy Policy, int Generation);
}
