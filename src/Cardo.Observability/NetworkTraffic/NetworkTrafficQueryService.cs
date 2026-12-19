using Cardo.Shared.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.Observability.NetworkTraffic;

/// <summary>
/// 基于 VictoriaMetrics (PromQL) 的全量网络流量（L4/L7/长连接）查询与多维聚合服务。
/// </summary>
public sealed partial class NetworkTrafficQueryService(
    ObserverMetricsClient client,
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<NetworkTrafficQueryService> logger)
{
    private readonly object _snapshotGate = new();
    private DateTimeOffset _snapshotExpiresAt = DateTimeOffset.MinValue;
    private RealtimeEbpfSnapshot _cachedSnapshot = RealtimeEbpfSnapshot.Empty;
    private Task<RealtimeEbpfSnapshot>? _inflightSnapshot;

    public async Task<NetworkTrafficStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        if (!client.Enabled)
        {
            return new NetworkTrafficStatus(false, null, 0, "disabled", "log_store_disabled");
        }

        try
        {
            var flowsTask = client.QueryInstantAsync(
                "count(count by (src_address,dst_address,dst_port,transport,direction) (rate(beyla_network_flow_bytes_total[2m]) > 0))",
                cancellationToken);
            var tsTask = client.QueryInstantAsync(
                "max(timestamp(beyla_network_flow_bytes_total))",
                cancellationToken);

            await Task.WhenAll(flowsTask, tsTask);

            var activeFlows = (int)Math.Round(FirstValue(flowsTask.Result));
            var lastTsSec = FirstValue(tsTask.Result);
            DateTimeOffset? lastSampleAt = lastTsSec > 0
                ? DateTimeOffset.FromUnixTimeSeconds((long)Math.Round(lastTsSec))
                : null;

            var fresh = lastSampleAt is { } ts && clock.UtcNow - ts <= TimeSpan.FromMinutes(5);
            return new NetworkTrafficStatus(
                fresh,
                lastSampleAt,
                activeFlows,
                fresh ? "ebpf_beyla" : "degraded_no_ebpf",
                fresh ? null : "no_recent_ebpf_samples");
        }
        catch (BusinessErrorException ex)
        {
            return new NetworkTrafficStatus(false, null, 0, "observer_unavailable", ex.Code);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "探测 eBPF 流量状态失败。");
            return new NetworkTrafficStatus(false, null, 0, "observer_unavailable", "probe_failed");
        }
    }

    public async Task<RealtimeEbpfSnapshot> GetRealtimeSnapshotAsync(CancellationToken cancellationToken)
    {
        if (!client.Enabled)
        {
            return RealtimeEbpfSnapshot.Empty;
        }

        Task<RealtimeEbpfSnapshot> pending;
        lock (_snapshotGate)
        {
            var now = clock.UtcNow;
            if (now < _snapshotExpiresAt)
            {
                return _cachedSnapshot;
            }

            _inflightSnapshot ??= RefreshSnapshotAsync(cancellationToken);
            pending = _inflightSnapshot;
        }

        return await pending;
    }

    private async Task<RealtimeEbpfSnapshot> RefreshSnapshotAsync(CancellationToken cancellationToken)
    {
        try
        {
            var dirTask = client.QueryInstantAsync(
                "sum by (direction) (rate(beyla_network_flow_bytes_total[2m]))",
                cancellationToken);
            var flowTask = client.QueryInstantAsync(
                "count(count by (src_address,dst_address,dst_port,transport,direction) (rate(beyla_network_flow_bytes_total[2m]) > 0))",
                cancellationToken);

            await Task.WhenAll(dirTask, flowTask);

            double bytesIn = 0;
            double bytesOut = 0;
            foreach (var sample in dirTask.Result)
            {
                var dir = sample.Metric.GetValueOrDefault("direction", string.Empty);
                if (string.Equals(dir, "outbound", StringComparison.OrdinalIgnoreCase))
                {
                    bytesOut += sample.Value;
                }
                else
                {
                    bytesIn += sample.Value;
                }
            }

            var flows = (int)Math.Round(FirstValue(flowTask.Result));
            var snapshot = new RealtimeEbpfSnapshot(Math.Max(0, bytesIn), Math.Max(0, bytesOut), Math.Max(0, flows));

            lock (_snapshotGate)
            {
                _cachedSnapshot = snapshot;
                _snapshotExpiresAt = clock.UtcNow.AddSeconds(5);
                _inflightSnapshot = null;
            }

            return snapshot;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "实时大屏拉取 eBPF 带宽快照失败，返回空快照。");
            lock (_snapshotGate)
            {
                _snapshotExpiresAt = clock.UtcNow.AddSeconds(5);
                _inflightSnapshot = null;
                return _cachedSnapshot;
            }
        }
    }

    public async Task<NetworkTrafficOverview> GetOverviewAsync(
        string? windowRaw,
        NetworkTrafficFilter filter,
        CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(cancellationToken);
        var window = NetworkTrafficPromQl.NormalizeWindow(windowRaw);
        if (UseAgentSource(filter, status.Available))
        {
            return await GetAgentOverviewAsync(window, filter, cancellationToken);
        }

        if (!status.Available)
        {
            return EmptyOverview(status, window);
        }

        var selector = NetworkTrafficPromQl.BuildFlowSelector(filter);
        var l7Selector = NetworkTrafficPromQl.BuildL7Selector(filter, includeStatus: false);
        var l7ErrSelector = NetworkTrafficPromQl.BuildL7Selector(filter, includeStatus: true);

        var dirRateTask = client.QueryInstantAsync($"sum by (direction) (rate(beyla_network_flow_bytes_total{selector}[2m]))", cancellationToken);
        var dirIncTask = client.QueryInstantAsync($"sum by (direction) (increase(beyla_network_flow_bytes_total{selector}[{window}]))", cancellationToken);
        var protoRateTask = client.QueryInstantAsync($"sum by (transport) (rate(beyla_network_flow_bytes_total{selector}[2m]))", cancellationToken);
        var protoIncTask = client.QueryInstantAsync($"sum by (transport) (increase(beyla_network_flow_bytes_total{selector}[{window}]))", cancellationToken);
        var portRateTask = client.QueryInstantAsync($"topk(10, sum by (dst_port, transport) (rate(beyla_network_flow_bytes_total{selector}[2m])))", cancellationToken);
        var portIncTask = client.QueryInstantAsync($"topk(10, sum by (dst_port, transport) (increase(beyla_network_flow_bytes_total{selector}[{window}])))", cancellationToken);
        var l7PortRateTask = client.QueryInstantAsync($"sum(rate(beyla_network_flow_bytes_total{NetworkTrafficPromQl.BuildL7PortSelector(filter)}[2m]))", cancellationToken);
        var l7SvcTask = client.QueryInstantAsync($"sum by (service_name) (rate(http_server_request_duration_seconds_count{l7Selector}[2m]))", cancellationToken);
        var l7SvcErrTask = client.QueryInstantAsync($"sum by (service_name) (rate(http_server_request_duration_seconds_count{l7ErrSelector}[2m]))", cancellationToken);
        var l7P95Task = client.QueryInstantAsync($"histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket{l7Selector}[2m]))) * 1000", cancellationToken);

        await Task.WhenAll(
            dirRateTask, dirIncTask, protoRateTask, protoIncTask,
            portRateTask, portIncTask, l7PortRateTask, l7SvcTask, l7SvcErrTask, l7P95Task);

        var (bytesInSec, bytesOutSec) = SplitDirection(dirRateTask.Result);
        var (totalIn, totalOut) = SplitDirection(dirIncTask.Result);
        var totalRate = bytesInSec + bytesOutSec;
        var l7PortRate = FirstValue(l7PortRateTask.Result);
        var l7Share = totalRate > 0 ? Math.Clamp(l7PortRate / totalRate, 0, 1) : 0;
        var l4Share = totalRate > 0 ? Math.Max(0, 1 - l7Share) : 0;

        var byProtocol = NetworkTrafficPromQl.BuildBreakdowns(
            protoRateTask.Result,
            protoIncTask.Result,
            "transport",
            totalRate,
            m => m.GetValueOrDefault("transport", "TCP"));
        var byPort = NetworkTrafficPromQl.BuildBreakdowns(
            portRateTask.Result,
            portIncTask.Result,
            "dst_port",
            totalRate,
            m => $"{m.GetValueOrDefault("transport", "TCP")}:{m.GetValueOrDefault("dst_port", "0")}",
            keySelector: m => $"{m.GetValueOrDefault("transport", "TCP")}:{m.GetValueOrDefault("dst_port", "0")}");

        var (byService, l7Rps, l7ErrRate) = NetworkTrafficPromQl.BuildServiceBreakdowns(l7SvcTask.Result, l7SvcErrTask.Result);
        var l7P95Ms = FirstValue(l7P95Task.Result);

        return new NetworkTrafficOverview(
            true,
            status.LastSampleAt,
            window,
            bytesInSec,
            bytesOutSec,
            (long)Math.Round(totalIn),
            (long)Math.Round(totalOut),
            status.ActiveFlows,
            Math.Round(l4Share, 4),
            Math.Round(l7Share, 4),
            Math.Round(l7Rps, 2),
            Math.Round(l7ErrRate, 4),
            Math.Round(l7P95Ms, 2),
            byProtocol,
            byPort,
            byService,
            "ebpf",
            BuildScopeLabel(filter, "ebpf"));
    }

    private static (double In, double Out) SplitDirection(IReadOnlyList<PromVectorSample> samples)
    {
        double inbound = 0;
        double outbound = 0;
        foreach (var s in samples)
        {
            var dir = s.Metric.GetValueOrDefault("direction", string.Empty);
            if (string.Equals(dir, "outbound", StringComparison.OrdinalIgnoreCase))
            {
                outbound += s.Value;
            }
            else
            {
                inbound += s.Value;
            }
        }

        return (Math.Max(0, inbound), Math.Max(0, outbound));
    }

    private static double FirstValue(IReadOnlyList<PromVectorSample> samples)
        => samples.Count > 0 && !double.IsNaN(samples[0].Value) ? Math.Max(0, samples[0].Value) : 0;

    private static NetworkTrafficOverview EmptyOverview(NetworkTrafficStatus status, string window)
        => new(false, status.LastSampleAt, window, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], [], []);
}
