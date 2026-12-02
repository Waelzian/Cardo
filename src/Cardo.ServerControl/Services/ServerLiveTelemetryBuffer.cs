using System.Collections.Concurrent;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 1s 实时遥测的内存窗口：只保留最近 15 分钟，供详情页实时图使用。
/// 落库仍是 15s 原始样本；进程重启后实时窗口自然清空。
/// </summary>
public sealed class ServerLiveTelemetryBuffer
{
    private static readonly TimeSpan Retention = TimeSpan.FromMinutes(15);

    private sealed class ServerWindow
    {
        public readonly Queue<ServerMetricRow> Samples = new();
    }

    private readonly ConcurrentDictionary<Guid, ServerWindow> _windows = new();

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
}
