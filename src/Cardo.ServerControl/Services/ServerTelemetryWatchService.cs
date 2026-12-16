using System.Collections.Concurrent;
using Cardo.Agent.V1;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 详情页查看租约：只对正在查看的节点下发 1s 采样策略，租约结束后恢复默认 15s。
/// 多个查看者共享同一租约；策略通过既有 Session 控制流下发，不建立额外连接。
/// </summary>
public sealed class ServerTelemetryWatchService(
    ServerAgentSessionHub hub,
    IOptionsMonitor<ServerTelemetryOptions> options) : BackgroundService
{
    private sealed class Lease
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public DateTime ExpiresAt { get; set; }
        public DateTime LastSentAt { get; set; }
        public bool SentWatch { get; set; }
    }

    private readonly ConcurrentDictionary<Guid, Lease> _leases = new();

    public void Touch(Guid serverId)
    {
        var now = DateTime.UtcNow;
        var lease = _leases.GetOrAdd(serverId, _ => new Lease());
        lock (lease)
        {
            lease.ExpiresAt = now.AddSeconds(Math.Clamp(options.CurrentValue.WatchLeaseSeconds, 15, 300));
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            PushPolicies();
        }
    }

    private void PushPolicies()
    {
        var current = options.CurrentValue;
        var now = DateTime.UtcNow;

        foreach (var (serverId, lease) in _leases)
        {
            bool expired;
            lock (lease)
            {
                expired = lease.ExpiresAt <= now;
            }

            var message = BuildPolicy(lease, current, now);
            if (message is not null)
            {
                hub.TrySend(serverId, message);
            }

            if (expired)
            {
                _leases.TryRemove(new KeyValuePair<Guid, Lease>(serverId, lease));
            }
        }
    }

    private static ServerMessage? BuildPolicy(
        Lease lease,
        ServerTelemetryOptions current,
        DateTime now)
    {
        lock (lease)
        {
            if (lease.ExpiresAt <= now)
            {
                if (!lease.SentWatch)
                {
                    return null;
                }

                lease.SentWatch = false;
                return new ServerMessage
                {
                    TelemetryPolicy = new TelemetryPolicy
                    {
                        Revision = 1,
                        SampleIntervalMs = Math.Clamp(current.DefaultSampleIntervalMs, 1_000, 60_000),
                        ReportIntervalMs = Math.Clamp(current.DefaultReportIntervalMs, 1_000, 60_000),
                        MaxBatchSamples = Math.Clamp(current.MaxBatchSamples, 1, 240),
                    },
                };
            }

            if (lease.SentWatch && now - lease.LastSentAt < TimeSpan.FromSeconds(10))
            {
                return null;
            }

            lease.SentWatch = true;
            lease.LastSentAt = now;
            return new ServerMessage
            {
                TelemetryPolicy = new TelemetryPolicy
                {
                    Revision = 2,
                    SampleIntervalMs = Math.Clamp(current.WatchSampleIntervalMs, 500, 10_000),
                    ReportIntervalMs = Math.Clamp(current.WatchReportIntervalMs, 500, 10_000),
                    MaxBatchSamples = Math.Clamp(current.MaxBatchSamples, 1, 240),
                    LeaseId = lease.Id,
                    ExpiresAtUnixMs = new DateTimeOffset(lease.ExpiresAt, TimeSpan.Zero)
                        .ToUnixTimeMilliseconds(),
                },
            };
        }
    }
}
