using System.Threading.Channels;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.GatewayMetrics;

/// <summary>
/// 按需激活的网关 1s 实时观测中心：仅当某个部署有活跃 SSE 订阅者时才以 1s 周期直采指标，
/// 不写入 PG/VM，最后一个观看者断开后立即停止。
/// </summary>
public sealed partial class GatewayLiveWatchHub(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<GatewayMetricsOptions> options,
    ILogger<GatewayLiveWatchHub> logger) : IDisposable
{
    private const int MaxTotalViewers = 20;

    private sealed class WatchSession(CancellationTokenSource cts)
    {
        public readonly CancellationTokenSource Cts = cts;
        public readonly List<Channel<GatewayLiveFrame>> Subscribers = [];
    }

    private readonly object _gate = new();
    private readonly Dictionary<Guid, WatchSession> _sessions = new();
    private int _totalViewers;

    public GatewayLiveSubscription Subscribe(Guid deploymentId)
    {
        lock (_gate)
        {
            if (_totalViewers >= MaxTotalViewers)
            {
                throw new BusinessErrorException(429, "too_many_viewers", "同时观看实时指标的会话过多，请稍后再试。");
            }

            var channel = Channel.CreateBounded<GatewayLiveFrame>(new BoundedChannelOptions(8)
            {
                FullMode = BoundedChannelFullMode.DropOldest,
                SingleReader = true,
                SingleWriter = false,
            });

            if (!_sessions.TryGetValue(deploymentId, out var session))
            {
                session = new WatchSession(new CancellationTokenSource());
                _sessions[deploymentId] = session;
                _ = Task.Run(() => RunLoopAsync(deploymentId, session, session.Cts.Token));
            }

            session.Subscribers.Add(channel);
            _totalViewers++;
            return new GatewayLiveSubscription(this, deploymentId, channel);
        }
    }

    internal void Unsubscribe(Guid deploymentId, Channel<GatewayLiveFrame> channel)
    {
        lock (_gate)
        {
            if (!_sessions.TryGetValue(deploymentId, out var session))
            {
                channel.Writer.TryComplete();
                return;
            }

            if (!session.Subscribers.Remove(channel))
            {
                return;
            }

            _totalViewers = Math.Max(0, _totalViewers - 1);
            channel.Writer.TryComplete();

            if (session.Subscribers.Count == 0)
            {
                _sessions.Remove(deploymentId);
                session.Cts.Cancel();
            }
        }
    }

    private async Task RunLoopAsync(Guid deploymentId, WatchSession session, CancellationToken ct)
    {
        var previous = new Dictionary<Guid, (DateTimeOffset At, GatewayScrapeSnapshot Snapshot)>();
        var targets = await LoadTargetsAsync(deploymentId, ct);
        var loadedAt = DateTimeOffset.UtcNow;

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (DateTimeOffset.UtcNow - loadedAt > TimeSpan.FromSeconds(30))
                {
                    targets = await LoadTargetsAsync(deploymentId, ct);
                    loadedAt = DateTimeOffset.UtcNow;
                }

                var now = DateTimeOffset.UtcNow;
                double qps = 0, s2 = 0, s3 = 0, s4 = 0, s5 = 0, ingress = 0, egress = 0, conns = 0, denied = 0;
                var routeTotals = new Dictionary<string, (double Req, double Err)>(StringComparer.Ordinal);
                var bucketDeltas = new SortedDictionary<double, double>();
                var infDelta = 0d;
                var anyOk = false;

                foreach (var target in targets)
                {
                    var snap = await ScrapeOneAsync(target.Url, ct);
                    if (snap is null)
                    {
                        continue;
                    }

                    anyOk = true;
                    conns += snap.Connections.Where(c => c.State is "active" or "reading" or "writing").Sum(c => c.Value);

                    if (previous.TryGetValue(target.InstanceId, out var prev))
                    {
                        var sec = Math.Max(0.5, (now - prev.At).TotalSeconds);
                        AccumulateStatus(prev.Snapshot, snap, sec, ref qps, ref s2, ref s3, ref s4, ref s5, routeTotals);
                        AccumulateBandwidth(prev.Snapshot, snap, sec, ref ingress, ref egress);
                        AccumulateLatency(prev.Snapshot, snap, bucketDeltas, ref infDelta);
                        denied += Delta(snap.Counters.Denied, prev.Snapshot.Counters.Denied) / sec;
                    }

                    previous[target.InstanceId] = (now, snap);
                }

                var p95 = EstimateQuantile(bucketDeltas, infDelta, 0.95);
                var topRoutes = routeTotals
                    .OrderByDescending(kv => kv.Value.Req)
                    .Take(8)
                    .Select(kv => new GatewayLiveRoutePoint(
                        string.IsNullOrWhiteSpace(kv.Key) ? "default" : kv.Key,
                        Math.Round(kv.Value.Req, 2),
                        kv.Value.Req > 0 ? Math.Round(Math.Clamp(kv.Value.Err / kv.Value.Req, 0, 1), 4) : 0))
                    .ToList();

                var frame = new GatewayLiveFrame(
                    now,
                    Math.Round(qps, 2),
                    Math.Round(s2, 2),
                    Math.Round(s3, 2),
                    Math.Round(s4, 2),
                    Math.Round(s5, 2),
                    Math.Round(p95, 2),
                    Math.Round(ingress, 2),
                    Math.Round(egress, 2),
                    Math.Round(conns, 0),
                    Math.Round(denied, 2),
                    topRoutes,
                    Degraded: !anyOk);

                lock (_gate)
                {
                    foreach (var ch in session.Subscribers)
                    {
                        ch.Writer.TryWrite(frame);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 所有观看者断开。
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "网关实时观测循环结束：deployment={DeploymentId}", deploymentId);
        }
        finally
        {
            session.Cts.Dispose();
        }
    }

    private async Task<List<(Guid InstanceId, string Url)>> LoadTargetsAsync(Guid deploymentId, CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            var defaultPath = options.CurrentValue.Path;
            var endpoints = await db.GatewayEndpoints
                .AsNoTracking()
                .Where(x => x.Role == GatewayEndpointRoles.Metrics
                            && x.Enabled && x.DeletedAt == null
                            && x.Instance != null && x.Instance.DeploymentId == deploymentId
                            && x.Instance.Enabled && x.Instance.DeletedAt == null)
                .Select(x => new { x.InstanceId, x.Scheme, x.Host, x.Port, x.Path })
                .ToListAsync(ct);

            return endpoints
                .GroupBy(x => x.InstanceId)
                .Select(g =>
                {
                    var ep = g.First();
                    var path = string.IsNullOrWhiteSpace(ep.Path) ? defaultPath : ep.Path;
                    var url = new UriBuilder(ep.Scheme, ep.Host, ep.Port, path.StartsWith('/') ? path : "/" + path).Uri.ToString();
                    return (ep.InstanceId, url);
                })
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private async Task<GatewayScrapeSnapshot?> ScrapeOneAsync(string url, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Min(1500, Math.Max(600, options.CurrentValue.TimeoutMs))));
        try
        {
            var client = httpClientFactory.CreateClient("observability-gateway-metrics");
            using var resp = await client.GetAsync(url, timeout.Token);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            var body = await resp.Content.ReadAsStringAsync(timeout.Token);
            return PrometheusGatewayParser.TryParseSnapshot(body, out var snap) ? snap : null;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            foreach (var session in _sessions.Values)
            {
                session.Cts.Cancel();
                foreach (var ch in session.Subscribers)
                {
                    ch.Writer.TryComplete();
                }
            }

            _sessions.Clear();
            _totalViewers = 0;
        }
    }
}
