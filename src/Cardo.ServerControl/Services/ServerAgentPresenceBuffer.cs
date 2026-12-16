using System.Collections.Concurrent;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 会话心跳的批量缓冲：心跳只更新在线状态，不经过遥测写入链路。
/// worker 按秒刷库，避免每个节点每次心跳都执行一条 SQL。
/// </summary>
public sealed class ServerAgentPresenceBuffer
{
    private ConcurrentDictionary<Guid, DateTime> _beats = new();

    public void Touch(Guid serverId, DateTime utcNow)
        => _beats[serverId] = utcNow;

    public IReadOnlyDictionary<Guid, DateTime> Drain()
        => Interlocked.Exchange(ref _beats, new ConcurrentDictionary<Guid, DateTime>());

    public void Merge(IReadOnlyDictionary<Guid, DateTime> beats)
    {
        foreach (var (serverId, at) in beats)
        {
            _beats.AddOrUpdate(serverId, at, (_, existing) => existing > at ? existing : at);
        }
    }
}
