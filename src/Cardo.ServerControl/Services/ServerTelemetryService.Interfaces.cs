using System.Threading.Channels;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerTelemetryService
{
    public (IReadOnlyList<ServerMetricSampleResponse> Initial, ServerLiveSubscription Subscription, ServerMetricRow? LastRow)
        SubscribeLive(Guid serverId)
    {
        var subscription = live.Subscribe(serverId);
        var raw = live.Snapshot(serverId)
            .GroupBy(x => x.SampledAt)
            .OrderBy(group => group.Key)
            .Select(group => group.Last())
            .ToList();
        var points = raw.Select(ServerMetricMapping.FromRow).ToList();
        var initial = ApplyDerivedNetworkRates(points, smoothingSamples: 15);
        return (initial, subscription, raw.Count > 0 ? raw[^1] : null);
    }

    public static ServerMetricSampleResponse ToLiveSample(ServerMetricRow current, ServerMetricRow? previous)
    {
        var point = ServerMetricMapping.FromRow(current);
        var prevPoint = previous is null ? null : ServerMetricMapping.FromRow(previous);
        return DeriveNetworkRates(point, prevPoint);
    }

    public void TouchLiveViewer(Guid serverId) => live.TouchViewer(serverId);

    public async Task<ServerInterfacesResponse> GetInterfacesAsync(
        Guid serverId,
        string? windowKey,
        CancellationToken cancellationToken)
    {
        var exists = await db.Servers
            .AsNoTracking()
            .AnyAsync(x => x.Id == serverId && x.DeletedAt == null, cancellationToken);
        if (!exists)
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        var normalized = (windowKey ?? "1h").Trim().ToLowerInvariant();
        if (normalized == "live")
        {
            return new ServerInterfacesResponse("live", BuildLiveInterfaces(serverId));
        }

        var window = ServerTelemetryWindow.Parse(normalized);
        if (!observerStore.IsConfigured)
        {
            return new ServerInterfacesResponse(window.Key, BuildLiveInterfaces(serverId));
        }

        var to = clock.UtcNow.UtcDateTime;
        var from = to - window.Span;
        var spanSeconds = Math.Max(60, (int)window.Span.TotalSeconds);
        var step = Math.Clamp(spanSeconds / 180, 15, 600);
        var rateWin = step >= 300 ? "5m" : step >= 60 ? "2m" : "1m";
        var id = serverId.ToString("D");

        try
        {
            var rxRateTask = observerStore.QueryRangeAsync(
                $"rate(cardo_server_net_iface_rx_bytes_total{{server_id=\"{id}\"}}[{rateWin}])",
                from, to, step, cancellationToken);
            var txRateTask = observerStore.QueryRangeAsync(
                $"rate(cardo_server_net_iface_tx_bytes_total{{server_id=\"{id}\"}}[{rateWin}])",
                from, to, step, cancellationToken);
            var rxTotTask = observerStore.QueryInstantAsync(
                $"cardo_server_net_iface_rx_bytes_total{{server_id=\"{id}\"}}",
                cancellationToken);
            var txTotTask = observerStore.QueryInstantAsync(
                $"cardo_server_net_iface_tx_bytes_total{{server_id=\"{id}\"}}",
                cancellationToken);

            await Task.WhenAll(rxRateTask, txRateTask, rxTotTask, txTotTask);

            var pointsByIface = new Dictionary<string, SortedDictionary<DateTime, (double Rx, double Tx)>>(StringComparer.Ordinal);
            MergeSeries(pointsByIface, rxRateTask.Result, isTx: false);
            MergeSeries(pointsByIface, txRateTask.Result, isTx: true);

            var rxTotals = ExtractTotals(rxTotTask.Result);
            var txTotals = ExtractTotals(txTotTask.Result);
            var names = pointsByIface.Keys.Union(rxTotals.Keys).Union(txTotals.Keys)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();

            var items = names.Select(iface =>
            {
                var series = pointsByIface.TryGetValue(iface, out var map)
                    ? map.Select(kv => new ServerInterfacePointResponse(
                        ServerTime.ToOffset(kv.Key),
                        Math.Round(Math.Max(0, kv.Value.Rx), 2),
                        Math.Round(Math.Max(0, kv.Value.Tx), 2))).ToList()
                    : [];
                var last = series.Count > 0 ? series[^1] : null;
                return new ServerInterfaceSummaryResponse(
                    iface,
                    last?.RxBytesSec ?? 0,
                    last?.TxBytesSec ?? 0,
                    rxTotals.GetValueOrDefault(iface),
                    txTotals.GetValueOrDefault(iface),
                    series);
            }).ToList();

            return new ServerInterfacesResponse(window.Key, items);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new ServerInterfacesResponse(window.Key, BuildLiveInterfaces(serverId));
        }
    }

    private List<ServerInterfaceSummaryResponse> BuildLiveInterfaces(Guid serverId)
    {
        var rows = live.Snapshot(serverId)
            .GroupBy(x => x.SampledAt)
            .OrderBy(g => g.Key)
            .Select(g => g.Last())
            .ToList();
        if (rows.Count == 0)
        {
            return [];
        }

        var points = new Dictionary<string, List<ServerInterfacePointResponse>>(StringComparer.Ordinal);
        var totals = new Dictionary<string, (long Rx, long Tx)>(StringComparer.Ordinal);
        Dictionary<string, (long RxBytes, long TxBytes)>? prev = null;
        DateTime prevAt = default;

        foreach (var row in rows)
        {
            var cur = new Dictionary<string, (long RxBytes, long TxBytes)>(
                ServerMetricMapping.ParseNetworks(row.Networks),
                StringComparer.Ordinal);
            foreach (var (iface, counters) in cur)
            {
                totals[iface] = counters;
                if (!points.TryGetValue(iface, out var list))
                {
                    list = [];
                    points[iface] = list;
                }

                double rxRate = 0;
                double txRate = 0;
                if (prev is not null && prev.TryGetValue(iface, out var prevCounters))
                {
                    var seconds = (row.SampledAt - prevAt).TotalSeconds;
                    if (seconds >= 0.5 && counters.RxBytes >= prevCounters.RxBytes && counters.TxBytes >= prevCounters.TxBytes)
                    {
                        rxRate = (counters.RxBytes - prevCounters.RxBytes) / seconds;
                        txRate = (counters.TxBytes - prevCounters.TxBytes) / seconds;
                    }
                }

                list.Add(new ServerInterfacePointResponse(
                    ServerTime.ToOffset(row.SampledAt),
                    Math.Round(rxRate, 2),
                    Math.Round(txRate, 2)));
            }

            prev = cur;
            prevAt = row.SampledAt;
        }

        return totals.Keys
            .OrderBy(x => x, StringComparer.Ordinal)
            .Select(iface =>
            {
                var list = points.GetValueOrDefault(iface) ?? [];
                var last = list.Count > 0 ? list[^1] : null;
                var total = totals[iface];
                return new ServerInterfaceSummaryResponse(
                    iface,
                    last?.RxBytesSec ?? 0,
                    last?.TxBytesSec ?? 0,
                    total.Rx,
                    total.Tx,
                    list);
            })
            .ToList();
    }

    private static void MergeSeries(
        Dictionary<string, SortedDictionary<DateTime, (double Rx, double Tx)>> target,
        IReadOnlyList<PromSeriesResult> series,
        bool isTx)
    {
        foreach (var s in series)
        {
            var iface = s.Metric.GetValueOrDefault("iface", string.Empty);
            if (string.IsNullOrWhiteSpace(iface))
            {
                continue;
            }

            if (!target.TryGetValue(iface, out var map))
            {
                map = new SortedDictionary<DateTime, (double Rx, double Tx)>();
                target[iface] = map;
            }

            foreach (var (ts, val) in s.Points)
            {
                var safe = double.IsFinite(val) ? Math.Max(0, val) : 0;
                var existing = map.GetValueOrDefault(ts);
                map[ts] = isTx ? (existing.Rx, safe) : (safe, existing.Tx);
            }
        }
    }

    private static Dictionary<string, long> ExtractTotals(IReadOnlyList<PromSeriesResult> series)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var s in series)
        {
            var iface = s.Metric.GetValueOrDefault("iface", string.Empty);
            if (string.IsNullOrWhiteSpace(iface) || s.Points.Count == 0)
            {
                continue;
            }

            var val = s.Points[^1].Value;
            if (double.IsFinite(val) && val >= 0)
            {
                result[iface] = (long)Math.Round(val);
            }
        }

        return result;
    }
}
