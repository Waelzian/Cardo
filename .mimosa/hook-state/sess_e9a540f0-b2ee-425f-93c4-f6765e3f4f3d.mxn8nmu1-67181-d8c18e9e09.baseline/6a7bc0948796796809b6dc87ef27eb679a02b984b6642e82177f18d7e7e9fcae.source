using System.Threading.Channels;

namespace Cardo.Observability.RealtimeMap.Traffic;

/// <summary>单个 SSE 连接；Dispose 时通知 Hub 减少订阅者。</summary>
public sealed class RealtimeSubscription(
    RealtimeTrafficHub hub,
    Channel<RealtimeTrafficFrame> channel) : IDisposable
{
    private int _disposed;

    public ChannelReader<RealtimeTrafficFrame> Reader => channel.Reader;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            hub.Unsubscribe(channel);
        }
    }
}
