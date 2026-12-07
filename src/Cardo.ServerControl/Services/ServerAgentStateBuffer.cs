using System.Collections.Concurrent;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 代理心跳/状态的最新值缓冲。每次上报覆盖同 server 的旧值，
/// worker 刷库时整体交换字典，避免 10k 节点逐条写 PostgreSQL。
/// </summary>
public sealed class ServerAgentStateBuffer
{
    private ConcurrentDictionary<Guid, ServerAgentReport> _states = new();

    public void Set(Guid serverId, ServerAgentReport report) => _states[serverId] = report;

    /// <summary>取出当前快照；之后的上报进入新字典，不会与正在落库的快照竞争。</summary>
    public IReadOnlyDictionary<Guid, ServerAgentReport> Drain()
        => Interlocked.Exchange(ref _states, new ConcurrentDictionary<Guid, ServerAgentReport>());

    /// <summary>落库失败时把快照合并回去；已有更新的上报优先，避免旧状态覆盖新状态。</summary>
    public void Merge(IReadOnlyDictionary<Guid, ServerAgentReport> states)
    {
        foreach (var (serverId, report) in states)
        {
            _states.TryAdd(serverId, report);
        }
    }
}
