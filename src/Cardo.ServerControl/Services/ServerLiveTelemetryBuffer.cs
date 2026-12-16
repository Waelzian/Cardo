using System.Collections.Concurrent;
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
    private readonly Timer _janitor;
    private long _lastPruneTicks;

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

        lock (window.Samples)
        {
            foreach (var sample in samples)
            {
                if (sample.SampledAt < cutoff || sample.SampledAt > latestAllowed)
                {
                    continue;
                }

                window.Samples[sample.SampledAt] = sample;
            }

            TrimLocked(window.Samples, cutoff);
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

    public void Dispose() => _janitor.Dispose();
}
