using System.Threading.Channels;
using Cardo.Observability.NetworkTraffic;
using Cardo.Observability.RealtimeMap.Geo;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.RealtimeMap.Traffic;

/// <summary>
/// 按需激活的 1s 聚合器：第一个 SSE 订阅者到来时启动循环，最后一个离开时停止；
/// 没有观看者时不做日志存储查询，也不做 GeoIP 解析。
/// </summary>
public sealed class RealtimeTrafficHub(
    IServiceScopeFactory scopeFactory,
    RealtimeTrafficStore store,
    NetworkTrafficQueryService networkTraffic,
    GeoIpResolver geo,
    GatewayNodeCache nodeCache,
    IOptions<RealtimeMapOptions> options,
    ILogger<RealtimeTrafficHub> logger) : IDisposable
{
    private sealed record SubscriberEntry(Channel<RealtimeTrafficFrame> Channel, string? GatewayId);

    private readonly RealtimeMapOptions _options = options.Value;
    private readonly object _gate = new();
    private readonly List<SubscriberEntry> _subscribers = [];

    private CancellationTokenSource? _loopCts;
    private long _ticks;
    private DateTimeOffset? _lastTickAt;
    private string? _lastError;

    public RealtimeSubscription Subscribe(string? gatewayId = null)
    {
        var filterGw = string.IsNullOrWhiteSpace(gatewayId) ? null : gatewayId.Trim();
        lock (_gate)
        {
            if (!_options.Enabled)
            {
                throw new BusinessErrorException(
                    503,
                    "realtime_map_disabled",
                    "实时请求大屏未启用。");
            }

            if (_subscribers.Count >= Math.Max(1, _options.MaxSubscribers))
            {
                throw new BusinessErrorException(
                    429,
                    "too_many_viewers",
                    "同时观看大屏的会话过多，请稍后再试。");
            }

            var channel = Channel.CreateBounded<RealtimeTrafficFrame>(
                new BoundedChannelOptions(4)
                {
                    FullMode = BoundedChannelFullMode.DropOldest,
                    SingleReader = true,
                    SingleWriter = false,
                });

            _subscribers.Add(new SubscriberEntry(channel, filterGw));

            if (_subscribers.Count == 1)
            {
                StartLoopLocked();
            }

            return new RealtimeSubscription(this, channel);
        }
    }

    internal void Unsubscribe(Channel<RealtimeTrafficFrame> channel)
    {
        lock (_gate)
        {
            var removed = _subscribers.RemoveAll(s => ReferenceEquals(s.Channel, channel));
            if (removed == 0)
            {
                return;
            }

            channel.Writer.TryComplete();

            if (_subscribers.Count == 0)
            {
                StopLoopLocked();
            }
        }
    }

    public RealtimeMapStatus GetStatus()
    {
        lock (_gate)
        {
            return new RealtimeMapStatus(
                _options.Enabled,
                _subscribers.Count,
                _ticks,
                _lastTickAt,
                _lastError,
                _options.Table,
                nodeCache.Count,
                geo.GetStatus());
        }
    }

    private void StartLoopLocked()
    {
        _loopCts = new CancellationTokenSource();
        _ = Task.Run(() => RunAsync(_loopCts.Token));
    }

    private void StopLoopLocked()
    {
        _loopCts?.Cancel();
        _loopCts = null;
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));

            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                RealtimeTrafficFrame frame;

                try
                {
                    var nodes = await GetNodesAsync(cancellationToken);
                    var now = DateTimeOffset.UtcNow;
                    var to = now.AddSeconds(-1);
                    var from = to.AddSeconds(-1);

                    var queryTask = store.QueryAsync(from, to, cancellationToken);
                    var ebpfTask = networkTraffic.GetRealtimeSnapshotAsync(cancellationToken);
                    await Task.WhenAll(queryTask, ebpfTask);

                    var (rows, totals, routeRows) = queryTask.Result;
                    frame = RealtimeTrafficFrameBuilder.Build(
                        now,
                        rows,
                        totals,
                        routeRows,
                        nodes,
                        _options,
                        geo,
                        ebpfTask.Result);

                    lock (_gate)
                    {
                        _lastError = null;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "实时大屏聚合失败。");
                    frame = RealtimeTrafficFrameBuilder.Degraded(DateTimeOffset.UtcNow);

                    lock (_gate)
                    {
                        _lastError = ex.Message;
                    }
                }

                lock (_gate)
                {
                    _ticks++;
                    _lastTickAt = DateTimeOffset.UtcNow;
                    foreach (var entry in _subscribers)
                    {
                        var outbound = entry.GatewayId is null ? frame : FilterFrame(frame, entry.GatewayId);
                        entry.Channel.Writer.TryWrite(outbound);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 订阅者全部离开，正常停止。
        }
    }

    private async Task<IReadOnlyList<GatewayMapNode>> GetNodesAsync(CancellationToken cancellationToken)
    {
        if (nodeCache.TryGet(out var cached))
        {
            return cached;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var provider = scope.ServiceProvider.GetRequiredService<IGatewayMapNodeProvider>();
        return await nodeCache.GetAsync(provider, cancellationToken);
    }

    private static RealtimeTrafficFrame FilterFrame(RealtimeTrafficFrame frame, string gatewayId)
    {
        var arcs = frame.Arcs
            .Where(a => string.Equals(a.DstGatewayId, gatewayId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var routes = frame.TopRoutes
            .Where(r => string.Equals(r.GatewayId, gatewayId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var gateways = frame.Gateways
            .Where(g => string.Equals(g.GatewayId, gatewayId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var topIps = arcs
            .GroupBy(a => a.SrcIp, StringComparer.Ordinal)
            .Select(g =>
            {
                var first = g.First();
                var qps = g.Sum(x => x.Count);
                var blocked = g.Where(x => x.IsAttack).Sum(x => x.Count);
                return new RealtimeTopIp(first.SrcIp, first.SrcLabel, first.SrcCountry, first.SrcIsCn, first.SrcIsPrivate, qps, blocked, blocked > 0);
            })
            .OrderByDescending(x => x.Qps)
            .Take(8)
            .ToList();

        var totalQps = arcs.Sum(a => a.Count);
        var blockedQps = arcs.Where(a => a.IsAttack).Sum(a => a.Count);
        var summary = frame.Summary with
        {
            TotalQps = totalQps,
            BlockedQps = blockedQps,
            Arcs = arcs.Count,
        };

        return frame with
        {
            Summary = summary,
            Arcs = arcs,
            TopRoutes = routes,
            TopIps = topIps,
            Gateways = gateways,
        };
    }

    public void Dispose()
    {
        lock (_gate)
        {
            StopLoopLocked();
            foreach (var entry in _subscribers)
            {
                entry.Channel.Writer.TryComplete();
            }

            _subscribers.Clear();
        }
    }
}
