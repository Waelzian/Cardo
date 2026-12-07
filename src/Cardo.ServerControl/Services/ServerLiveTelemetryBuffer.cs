using System.Collections.Concurrent;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 1s 实时遥测的内存窗口：只保留最近 15 分钟，供详情页实时图使用。
/// 落库仍是 15s 原始样本；进程重启后实时窗口自然清空。
/// 只有被详情页订阅的服务器才保留窗口，避免大量代理把内存撑爆。
/// </summary>
public sealed class ServerLiveTelemetryBuffer : IDisposable
{
    private static readonly TimeSpan Retention = TimeSpan.FromMinutes(15);

    /// <summary>详情页每 10s 轮询一次实时接口；租约留出 45s，页面关闭后窗口随即停止增长。</summary>
    private static readonly TimeSpan ViewerLease = TimeSpan.FromSeconds(45);

    private static readonly TimeSpan PruneInterval = TimeSpan.FromMinutes(1);

    private sealed class ServerWindow
    {
        public readonly Queue<ServerMetricRow> Samples = new();
    }

    private readonly ConcurrentDictionary<Guid, ServerWindow> _windows = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _viewers = new();

    // 页面关闭后不再有 Append/TouchViewer 触发惰性清理，后台定时器兜底回收残留窗口。
    private readonly Timer _janitor;

    private long _lastPruneTicks;

    public ServerLiveTelemetryBuffer()
    {
        _janitor = new Timer(
            _ => Prune(force: true),
            null,
            PruneInterval,
            PruneInterval);
    }

    /// <summary>续约一次查看租约；前端每次请求实时序列时调用。</summary>
    public void TouchViewer(Guid serverId)
    {
        _viewers[serverId] = DateTime.UtcNow.Add(ViewerLease);
        PruneIfDue();
    }

    /// <summary>租约仍有效时返回 true；过期的租约在这里顺手清除。</summary>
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
        var cutoff = DateTime.UtcNow - Retention;

        lock (window.Samples)
        {
            foreach (var sample in samples)
            {
                window.Samples.Enqueue(sample);
            }

            while (window.Samples.Count > 0 && window.Samples.Peek().SampledAt < cutoff)
            {
                window.Samples.Dequeue();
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
        var result = new List<ServerMetricRow>();

        lock (window.Samples)
        {
            while (window.Samples.Count > 0 && window.Samples.Peek().SampledAt < cutoff)
            {
                window.Samples.Dequeue();
            }

            result.AddRange(window.Samples);
        }

        return result;
    }

    /// <summary>
    /// 淘汰超过保留期且没有有效查看租约的服务器键；每分钟最多扫描一次，
    /// 避免每个遥测批次都遍历整个字典。
    /// </summary>
    private void PruneIfDue() => Prune(force: false);

    private void Prune(bool force)
    {
        var now = DateTime.UtcNow;
        var last = Interlocked.Read(ref _lastPruneTicks);

        if (!force && last != 0 && now - new DateTime(last, DateTimeKind.Utc) < PruneInterval)
        {
            return;
        }

        if (!force && Interlocked.CompareExchange(ref _lastPruneTicks, now.Ticks, last) != last)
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
                    stale = window.Samples.Count == 0 || window.Samples.Last().SampledAt < cutoff;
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
