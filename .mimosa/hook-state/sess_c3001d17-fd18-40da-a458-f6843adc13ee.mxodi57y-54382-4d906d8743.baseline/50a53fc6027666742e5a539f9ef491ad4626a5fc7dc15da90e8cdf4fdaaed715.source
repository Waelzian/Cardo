using System.Collections.Concurrent;

namespace Cardo.ServerControl.Services;

public sealed record ServerMetricRateBaseline(DateTime SampledAt, long RxBytes, long TxBytes, DateTime TouchedAt);

/// <summary>
/// 派生网络速率所需的上一落库样点。10k 节点下每批查库不可接受，
/// 改为进程内保存（约 10k × 64B）；重启后首批没有基线，沿用代理瞬时值。
/// </summary>
public sealed class ServerMetricRateBaselineStore : IDisposable
{
    private static readonly TimeSpan Retention = TimeSpan.FromHours(1);
    private static readonly TimeSpan PruneInterval = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<Guid, ServerMetricRateBaseline> _baselines = new();
    private readonly Timer _janitor;

    public ServerMetricRateBaselineStore()
    {
        _janitor = new Timer(_ => Prune(), null, PruneInterval, PruneInterval);
    }

    public bool TryGet(Guid serverId, out ServerMetricRateBaseline baseline)
        => _baselines.TryGetValue(serverId, out baseline!);

    public void Set(Guid serverId, DateTime sampledAt, long rxBytes, long txBytes)
        => _baselines[serverId] = new ServerMetricRateBaseline(
            sampledAt,
            rxBytes,
            txBytes,
            DateTime.UtcNow);

    private void Prune()
    {
        var cutoff = DateTime.UtcNow - Retention;

        foreach (var (serverId, baseline) in _baselines)
        {
            if (baseline.TouchedAt < cutoff)
            {
                _baselines.TryRemove(new KeyValuePair<Guid, ServerMetricRateBaseline>(serverId, baseline));
            }
        }
    }

    public void Dispose() => _janitor.Dispose();
}
