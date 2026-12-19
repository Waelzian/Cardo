using System.Collections.Concurrent;
using System.Threading.Channels;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 实时遥测内存窗口：只保留最近 15 分钟且按时间排序去重，供详情页实时图使用。
/// 只有被详情页订阅的服务器才保留，单个窗口与保留期都有硬上限。
/// </summary>
public sealed class ServerLiveTelemetryBuffer : IDisposable
{
    private static readonly TimeSpan Retention = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ViewerLease = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan PruneInterval = TimeSpan.FromMinutes(1);
    private const int MaxSamplesPerServer = 1_200;
    private static readonly TimeSpan FutureAllowance = TimeSpan.FromSeconds(60);

    private sealed class ServerWindow
    {
        public readonly SortedDictionary<DateTime, ServerMetricRow> Samples = new();
    }

    private readonly ConcurrentDictionary<Guid, ServerWindow> _windows = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _viewers = new();
    private readonly ConcurrentDictionary<Guid, List<Channel<ServerMetricRow>>> _subscribers = new();
    private readonly Timer _janitor;
    private long _lastPruneTicks;

    public ServerLiveSubscription Subscribe(Guid serverId)
    {
        TouchViewer(serverId);
        var channel = Channel.CreateBounded<ServerMetricRow>(new BoundedChannelOptions(32)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });

        var list = _subscribers.GetOrAdd(serverId, _ => []);
        lock (list)
        {
            list.Add(channel);
        }

        return new ServerLiveSubscription(this, serverId, channel);
    }

    internal void Unsubscribe(Guid serverId, Channel<ServerMetricRow> channel)
    {
        if (!_subscribers.TryGetValue(serverId, out var list))
        {
            channel.Writer.TryComplete();
            return;
        }

        lock (list)
        {
            list.Remove(channel);
        }

        channel.Writer.TryComplete();
    }

    public ServerLiveTelemetryBuffer()
    {
        _janitor = new Timer(_ => Prune(), null, PruneInterval, PruneInterval);
    }

    public void TouchViewer(Guid serverId)
    {
        _viewers[serverId] = DateTime.UtcNow.Add(ViewerLease);
        PruneIfDue();
    }

    public bool IsWatched(Guid serverId)
    {
        if (!_viewers.TryGetValue(serverId, out var expiresAt))
        {
            return false;
        }

        if (expiresAt > DateTime.UtcNow)
        {
            return true;
        }

        _viewers.TryRemove(new KeyValuePair<Guid, DateTime>(serverId, expiresAt));
        return false;
    }

    public void Append(Guid serverId, IEnumerable<ServerMetricRow> samples)
    {
        var window = _windows.GetOrAdd(serverId, _ => new ServerWindow());
        var now = DateTime.UtcNow;
        var cutoff = now - Retention;
        var latestAllowed = now + FutureAllowance;

        var accepted = new List<ServerMetricRow>();
        lock (window.Samples)
        {
            foreach (var sample in samples)
            {
                if (sample.SampledAt < cutoff || sample.SampledAt > latestAllowed)
                {
                    continue;
                }

                window.Samples[sample.SampledAt] = sample;
                accepted.Add(sample);
            }

            TrimLocked(window.Samples, cutoff);
        }

        if (accepted.Count > 0 && _subscribers.TryGetValue(serverId, out var listeners))
        {
            List<Channel<ServerMetricRow>> snapshot;
            lock (listeners)
            {
                snapshot = listeners.ToList();
            }

            foreach (var sample in accepted)
            {
                foreach (var listener in snapshot)
                {
                    listener.Writer.TryWrite(sample);
                }
            }
        }

        PruneIfDue();
    }

    public IReadOnlyList<ServerMetricRow> Snapshot(Guid serverId)
    {
        if (!_windows.TryGetValue(serverId, out var window))
        {
            return [];
        }

        var cutoff = DateTime.UtcNow - Retention;

        lock (window.Samples)
        {
            TrimLocked(window.Samples, cutoff);
            return window.Samples.Values.ToList();
        }
    }

    private static void TrimLocked(SortedDictionary<DateTime, ServerMetricRow> samples, DateTime cutoff)
    {
        while (samples.Count > 0)
        {
            var first = samples.First();
            if (first.Key < cutoff)
            {
                samples.Remove(first.Key);
                continue;
            }

            break;
        }

        while (samples.Count > MaxSamplesPerServer)
        {
            samples.Remove(samples.First().Key);
        }
    }

    private void PruneIfDue() => Prune();

    private void Prune()
    {
        var now = DateTime.UtcNow;
        var last = Interlocked.Read(ref _lastPruneTicks);
        if (last != 0 && now - new DateTime(last, DateTimeKind.Utc) < PruneInterval)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _lastPruneTicks, now.Ticks, last) != last)
        {
            return;
        }

        var cutoff = now - Retention;
        try
        {
            foreach (var (serverId, window) in _windows)
            {
                if (IsWatched(serverId))
                {
                    continue;
                }

                bool stale;
                lock (window.Samples)
                {
                    TrimLocked(window.Samples, cutoff);
                    stale = window.Samples.Count == 0;
                }

                if (stale)
                {
                    _windows.TryRemove(new KeyValuePair<Guid, ServerWindow>(serverId, window));
                }
            }

            foreach (var (serverId, expiresAt) in _viewers)
            {
                if (expiresAt <= now)
                {
                    _viewers.TryRemove(new KeyValuePair<Guid, DateTime>(serverId, expiresAt));
                }
            }
        }
        catch (Exception)
        {
            // 后台清理不能因为单次并发修改终止进程；下一轮继续。
        }
    }

    public void Dispose()
    {
        _janitor.Dispose();
        foreach (var (_, list) in _subscribers)
        {
            lock (list)
            {
                foreach (var channel in list)
                {
                    channel.Writer.TryComplete();
                }

                list.Clear();
            }
        }
    }
}

public sealed class ServerLiveSubscription(
    ServerLiveTelemetryBuffer owner,
    Guid serverId,
    Channel<ServerMetricRow> channel) : IDisposable
{
    public ChannelReader<ServerMetricRow> Reader => channel.Reader;

    public void Dispose() => owner.Unsubscribe(serverId, channel);
}
