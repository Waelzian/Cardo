using Cardo.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.Observability.NetworkTraffic;

public sealed partial class NetworkTrafficQueryService
{
    private bool UseAgentSource(NetworkTrafficFilter filter, bool ebpfAvailable)
    {
        var source = (filter.Source ?? "auto").Trim().ToLowerInvariant();
        if (source == "agent")
        {
            return true;
        }

        if (source == "ebpf")
        {
            return false;
        }

        return !string.IsNullOrWhiteSpace(filter.ServerId) || !ebpfAvailable;
    }

    public async Task<NetworkTrafficScopesResponse> GetScopesAsync(CancellationToken cancellationToken)
    {
        var status = await GetStatusAsync(cancellationToken);
        var ifacesByServer = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        var ebpfIfaces = new SortedSet<string>(StringComparer.Ordinal);

        if (client.Enabled)
        {
            try
            {
                var agentTask = client.QueryInstantAsync(
                    "count by (server_id, iface) (cardo_server_net_iface_rx_bytes_total)",
                    cancellationToken);
                var ebpfTask = status.Available
                    ? client.QueryInstantAsync("count by (iface) (beyla_network_flow_bytes_total)", cancellationToken)
                    : Task.FromResult<IReadOnlyList<PromVectorSample>>([]);
                await Task.WhenAll(agentTask, ebpfTask);

                foreach (var s in agentTask.Result)
                {
                    var sid = s.Metric.GetValueOrDefault("server_id", string.Empty);
                    var iface = s.Metric.GetValueOrDefault("iface", string.Empty);
                    if (sid.Length == 0 || iface.Length == 0) continue;
                    if (!ifacesByServer.TryGetValue(sid, out var set))
                    {
                        set = new SortedSet<string>(StringComparer.Ordinal);
                        ifacesByServer[sid] = set;
                    }

                    set.Add(iface);
                }

                foreach (var s in ebpfTask.Result)
                {
                    var iface = s.Metric.GetValueOrDefault("iface", string.Empty);
                    if (iface.Length > 0) ebpfIfaces.Add(iface);
                }
            }
            catch
            {
                // 保持降级，仅返回数据库中的节点/网关列表。
            }
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var nodes = await db.Servers
            .AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .OrderBy(x => x.Name)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync(cancellationToken);
        var gateways = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .OrderBy(x => x.Name)
            .Select(x => new TrafficGatewayScope(x.Id, x.Name))
            .ToListAsync(cancellationToken);

        var nodeScopes = nodes
            .Select(n => new TrafficNodeScope(
                n.Id,
                n.Name,
                ifacesByServer.TryGetValue(n.Id.ToString("D"), out var set) ? set.ToList() : []))
            .ToList();

        return new NetworkTrafficScopesResponse(nodeScopes, gateways, ebpfIfaces.ToList(), status.Available);
    }

    private async Task<NetworkTrafficOverview> GetAgentOverviewAsync(
        string window,
        NetworkTrafficFilter filter,
        CancellationToken cancellationToken)
    {
        if (!client.Enabled)
        {
            return new NetworkTrafficOverview(false, null, window, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], [], [], "agent", BuildScopeLabel(filter, "agent"));
        }

        var selector = BuildAgentSelector(filter);
        var rxRateTask = client.QueryInstantAsync($"sum(rate(cardo_server_net_iface_rx_bytes_total{selector}[2m]))", cancellationToken);
        var txRateTask = client.QueryInstantAsync($"sum(rate(cardo_server_net_iface_tx_bytes_total{selector}[2m]))", cancellationToken);
        var rxIncTask = client.QueryInstantAsync($"sum(increase(cardo_server_net_iface_rx_bytes_total{selector}[{window}]))", cancellationToken);
        var txIncTask = client.QueryInstantAsync($"sum(increase(cardo_server_net_iface_tx_bytes_total{selector}[{window}]))", cancellationToken);
        var ifaceRateTask = client.QueryInstantAsync($"topk(10, sum by (iface) (rate(cardo_server_net_iface_rx_bytes_total{selector}[2m]) + rate(cardo_server_net_iface_tx_bytes_total{selector}[2m])))", cancellationToken);
        var ifaceIncTask = client.QueryInstantAsync($"topk(10, sum by (iface) (increase(cardo_server_net_iface_rx_bytes_total{selector}[{window}]) + increase(cardo_server_net_iface_tx_bytes_total{selector}[{window}])))", cancellationToken);

        await Task.WhenAll(rxRateTask, txRateTask, rxIncTask, txIncTask, ifaceRateTask, ifaceIncTask);

        var bytesIn = FirstValue(rxRateTask.Result);
        var bytesOut = FirstValue(txRateTask.Result);
        var totalIn = FirstValue(rxIncTask.Result);
        var totalOut = FirstValue(txIncTask.Result);
        var totalRate = bytesIn + bytesOut;

        var byPort = NetworkTrafficPromQl.BuildBreakdowns(
            ifaceRateTask.Result, ifaceIncTask.Result, "iface", totalRate, m => m.GetValueOrDefault("iface", "unknown"));

        var available = bytesIn > 0 || bytesOut > 0 || totalIn > 0 || totalOut > 0 || ifaceRateTask.Result.Count > 0;
        return new NetworkTrafficOverview(
            available, clock.UtcNow, window, bytesIn, bytesOut,
            (long)Math.Round(totalIn), (long)Math.Round(totalOut),
            ifaceRateTask.Result.Count, 1.0, 0, 0, 0, 0,
            [], byPort, [], "agent", BuildScopeLabel(filter, "agent"));
    }

    private async Task<NetworkTrafficSeriesResponse> GetAgentSeriesAsync(
        string window,
        NetworkTrafficFilter filter,
        CancellationToken cancellationToken)
    {
        var (span, stepSeconds, rateWindow) = NetworkTrafficPromQl.ResolveWindowSpec(window);
        if (!client.Enabled)
        {
            return new NetworkTrafficSeriesResponse(false, window, stepSeconds, [], "agent", BuildScopeLabel(filter, "agent"));
        }

        var to = clock.UtcNow;
        var from = to.Subtract(span);
        var selector = BuildAgentSelector(filter);
        var rxTask = client.QueryRangeAsync(
            $"sum(rate(cardo_server_net_iface_rx_bytes_total{selector}[{rateWindow}]))",
            from, to, stepSeconds, cancellationToken);
        var txTask = client.QueryRangeAsync(
            $"sum(rate(cardo_server_net_iface_tx_bytes_total{selector}[{rateWindow}]))",
            from, to, stepSeconds, cancellationToken);

        await Task.WhenAll(rxTask, txTask);

        var map = new SortedDictionary<DateTimeOffset, (double In, double Out, double Rps, double Err, double P95)>();
        NetworkTrafficPromQl.MergeScalarSeries(map, rxTask.Result, (cur, val) => (val, cur.Out, cur.Rps, cur.Err, cur.P95));
        NetworkTrafficPromQl.MergeScalarSeries(map, txTask.Result, (cur, val) => (cur.In, val, cur.Rps, cur.Err, cur.P95));

        var points = map.Select(kv => new NetworkTrafficSeriesPoint(
            kv.Key, Math.Round(kv.Value.In, 2), Math.Round(kv.Value.Out, 2), 0, 0, 0)).ToList();

        return new NetworkTrafficSeriesResponse(points.Count > 0, window, stepSeconds, points, "agent", BuildScopeLabel(filter, "agent"));
    }

    private async Task<NetworkTrafficFlowsResponse> GetAgentFlowsAsync(
        string window,
        NetworkTrafficFilter filter,
        int take,
        CancellationToken cancellationToken)
    {
        if (!client.Enabled)
        {
            return new NetworkTrafficFlowsResponse(false, window, "iface", []);
        }

        var selector = BuildAgentSelector(filter);
        var rxTask = client.QueryInstantAsync(
            $"topk({take}, sum by (server_id, iface) (rate(cardo_server_net_iface_rx_bytes_total{selector}[2m])))",
            cancellationToken);
        var txTask = client.QueryInstantAsync(
            $"topk({take}, sum by (server_id, iface) (rate(cardo_server_net_iface_tx_bytes_total{selector}[2m])))",
            cancellationToken);
        var rxTotTask = client.QueryInstantAsync(
            $"sum by (server_id, iface) (increase(cardo_server_net_iface_rx_bytes_total{selector}[{window}]))",
            cancellationToken);
        var txTotTask = client.QueryInstantAsync(
            $"sum by (server_id, iface) (increase(cardo_server_net_iface_tx_bytes_total{selector}[{window}]))",
            cancellationToken);

        await Task.WhenAll(rxTask, txTask, rxTotTask, txTotTask);

        var nameMap = await LoadServerNamesAsync(cancellationToken);
        var combined = new Dictionary<string, (string ServerId, string Iface, double InBps, double OutBps, double InTot, double OutTot)>(StringComparer.Ordinal);

        void Merge(IReadOnlyList<PromVectorSample> list, Action<string, string, double> assign)
        {
            foreach (var s in list)
            {
                var sid = s.Metric.GetValueOrDefault("server_id", string.Empty);
                var iface = s.Metric.GetValueOrDefault("iface", "unknown");
                assign(sid, iface, Math.Max(0, s.Value));
            }
        }

        Merge(rxTask.Result, (sid, iface, v) =>
        {
            var key = $"{sid}|{iface}";
            var cur = combined.GetValueOrDefault(key, (sid, iface, 0, 0, 0, 0));
            combined[key] = (sid, iface, cur.InBps + v, cur.OutBps, cur.InTot, cur.OutTot);
        });
        Merge(txTask.Result, (sid, iface, v) =>
        {
            var key = $"{sid}|{iface}";
            var cur = combined.GetValueOrDefault(key, (sid, iface, 0, 0, 0, 0));
            combined[key] = (sid, iface, cur.InBps, cur.OutBps + v, cur.InTot, cur.OutTot);
        });
        Merge(rxTotTask.Result, (sid, iface, v) =>
        {
            var key = $"{sid}|{iface}";
            var cur = combined.GetValueOrDefault(key, (sid, iface, 0, 0, 0, 0));
            combined[key] = (sid, iface, cur.InBps, cur.OutBps, cur.InTot + v, cur.OutTot);
        });
        Merge(txTotTask.Result, (sid, iface, v) =>
        {
            var key = $"{sid}|{iface}";
            var cur = combined.GetValueOrDefault(key, (sid, iface, 0, 0, 0, 0));
            combined[key] = (sid, iface, cur.InBps, cur.OutBps, cur.InTot, cur.OutTot + v);
        });

        var grandRate = combined.Values.Sum(x => x.InBps + x.OutBps);
        var items = new List<NetworkTrafficFlowItem>();
        foreach (var entry in combined.Values.OrderByDescending(x => x.InBps + x.OutBps).Take(take))
        {
            var nodeName = nameMap.GetValueOrDefault(entry.ServerId, entry.ServerId);
            if (filter.Direction != "outbound")
            {
                items.Add(new NetworkTrafficFlowItem(
                    $"{entry.ServerId}|{entry.Iface}|in", nodeName, entry.Iface, null,
                    "NIC", "inbound", nodeName, Math.Round(entry.InBps, 2), (long)Math.Round(entry.InTot),
                    grandRate > 0 ? Math.Round(entry.InBps / grandRate, 4) : 0, true));
            }
            if (filter.Direction != "inbound")
            {
                items.Add(new NetworkTrafficFlowItem(
                    $"{entry.ServerId}|{entry.Iface}|out", nodeName, entry.Iface, null,
                    "NIC", "outbound", nodeName, Math.Round(entry.OutBps, 2), (long)Math.Round(entry.OutTot),
                    grandRate > 0 ? Math.Round(entry.OutBps / grandRate, 4) : 0, true));
            }
        }

        return new NetworkTrafficFlowsResponse(items.Count > 0, window, "iface", items);
    }

    private async Task<Dictionary<string, string>> LoadServerNamesAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        return await db.Servers.AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .ToDictionaryAsync(x => x.Id.ToString("D"), x => x.Name, StringComparer.OrdinalIgnoreCase, ct);
    }

    private static string BuildAgentSelector(NetworkTrafficFilter filter)
    {
        var parts = new List<string>(2);
        var sid = ObserverMetricsClient.SanitizeLabelValue(filter.ServerId, 64);
        if (sid.Length > 0) parts.Add($"server_id=\"{sid}\"");
        var iface = ObserverMetricsClient.SanitizeLabelValue(filter.Iface, 64);
        if (iface.Length > 0) parts.Add($"iface=\"{iface}\"");
        return parts.Count == 0 ? string.Empty : "{" + string.Join(",", parts) + "}";
    }

    private static string BuildScopeLabel(NetworkTrafficFilter filter, string mode)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(filter.ServerId)) parts.Add($"server:{filter.ServerId}");
        if (!string.IsNullOrWhiteSpace(filter.Iface)) parts.Add($"iface:{filter.Iface}");
        if (parts.Count == 0) return mode == "agent" ? "all-nodes-nic" : "all-ebpf-probes";
        return string.Join(" · ", parts);
    }
}
