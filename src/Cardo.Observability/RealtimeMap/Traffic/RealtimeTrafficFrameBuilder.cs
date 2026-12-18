using Cardo.Observability.NetworkTraffic;
using Cardo.Observability.RealtimeMap.Geo;
using Cardo.Shared;

namespace Cardo.Observability.RealtimeMap.Traffic;

/// <summary>把聚合结果组装成 SSE 帧；Geo 解析失败的行计入 unresolved，不生成飞线。</summary>
internal static class RealtimeTrafficFrameBuilder
{
    private const int TopListSize = 6;

    public static RealtimeTrafficFrame Build(
        DateTimeOffset now,
        IReadOnlyList<RealtimeTrafficRow> rows,
        RealtimeTrafficTotals totals,
        IReadOnlyList<RealtimeRouteRow> routeRows,
        IReadOnlyList<GatewayMapNode> nodes,
        RealtimeMapOptions options,
        GeoIpResolver geo,
        RealtimeEbpfSnapshot? ebpf = null)
    {
        var arcs = BuildArcs(rows, nodes, options, geo, out var unresolved);
        var topRoutes = BuildTopRoutes(routeRows, nodes);
        var topIps = BuildTopIps(arcs);
        var gateways = BuildGateways(rows, nodes, options);

        return new RealtimeTrafficFrame(
            now.ToUnixTimeSeconds(),
            now,
            totals.MinSampleRate is > 0 and < 0.999,
            false,
            new RealtimeTrafficSummary(
                (long)Math.Round(totals.Total),
                (long)Math.Round(totals.Blocked),
                arcs.Count,
                unresolved,
                (long)Math.Round(totals.Status2xx),
                (long)Math.Round(totals.Status3xx),
                (long)Math.Round(totals.Status4xx),
                (long)Math.Round(totals.Status5xx),
                (long)Math.Round(ebpf?.BytesInPerSec ?? 0),
                (long)Math.Round(ebpf?.BytesOutPerSec ?? 0),
                ebpf?.ActiveFlows ?? 0),
            arcs,
            topRoutes,
            topIps,
            gateways);
    }

    public static RealtimeTrafficFrame Degraded(DateTimeOffset now)
        => new(
            now.ToUnixTimeSeconds(),
            now,
            false,
            true,
            new RealtimeTrafficSummary(0, 0, 0, 0),
            [],
            [],
            [],
            []);

    private static List<RealtimeTrafficArc> BuildArcs(
        IReadOnlyList<RealtimeTrafficRow> rows,
        IReadOnlyList<GatewayMapNode> nodes,
        RealtimeMapOptions options,
        GeoIpResolver geo,
        out int unresolved)
    {
        var arcs = new List<RealtimeTrafficArc>(rows.Count);
        var limit = Math.Clamp(options.TopArcs, 1, 500);
        unresolved = 0;

        foreach (var row in rows.Take(limit))
        {
            var result = geo.Resolve(row.ClientIp);

            if (result.Longitude is null || result.Latitude is null)
            {
                unresolved++;
                continue;
            }

            var node = FindNode(nodes, row.GatewayId);
            var destination = node is null
                ? null
                : new[]
                {
                    node.Longitude ?? options.DefaultLongitude,
                    node.Latitude ?? options.DefaultLatitude,
                };

            arcs.Add(new RealtimeTrafficArc(
                row.ClientIp,
                result.Label,
                [result.Longitude.Value, result.Latitude.Value],
                result.CountryCode,
                string.Equals(result.CountryCode, "CN", StringComparison.OrdinalIgnoreCase),
                result.IsPrivate,
                node?.Id.ToString(),
                node?.RegionLabel ?? node?.Name ?? "未知网关",
                destination ?? [options.DefaultLongitude, options.DefaultLatitude],
                row.IsAttack,
                row.RejectReason,
                row.SamplePath,
                (long)Math.Round(row.Count)));
        }

        return arcs;
    }

    /// <summary>路径排行：网关名在帧内解析，避免大屏显示裸 GUID。</summary>
    private static List<RealtimeTopRoute> BuildTopRoutes(
        IReadOnlyList<RealtimeRouteRow> routeRows,
        IReadOnlyList<GatewayMapNode> nodes)
    {
        var result = new List<RealtimeTopRoute>(Math.Min(routeRows.Count, TopListSize));

        foreach (var row in routeRows.Take(TopListSize))
        {
            var node = FindNode(nodes, row.GatewayId);
            result.Add(new RealtimeTopRoute(
                row.Path,
                string.IsNullOrWhiteSpace(row.RouteId) ? null : row.RouteId,
                node?.Id.ToString() ?? (string.IsNullOrWhiteSpace(row.GatewayId) ? null : row.GatewayId),
                node?.RegionLabel ?? node?.Name ?? "未知网关",
                (long)Math.Round(row.Qps),
                (long)Math.Round(row.BlockedQps)));
        }

        return result;
    }

    /// <summary>来源 IP 排行：按已解析的飞线汇总，同一 IP 的多网关流量合并。</summary>
    private static List<RealtimeTopIp> BuildTopIps(IReadOnlyList<RealtimeTrafficArc> arcs)
    {
        return arcs
            .GroupBy(x => x.SrcIp, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var first = group.First();
                var qps = group.Sum(x => x.Count);
                var blocked = group.Where(x => x.IsAttack).Sum(x => x.Count);

                return new RealtimeTopIp(
                    first.SrcIp,
                    first.SrcLabel,
                    first.SrcCountry,
                    first.SrcIsCn,
                    first.SrcIsPrivate,
                    qps,
                    blocked,
                    blocked > 0);
            })
            .OrderByDescending(x => x.Qps)
            .Take(TopListSize)
            .ToList();
    }

    /// <summary>网关负载：先按当前真实流量汇总，再补齐所有节点，便于大屏展示静默枢纽。</summary>
    private static List<RealtimeGatewayLoad> BuildGateways(
        IReadOnlyList<RealtimeTrafficRow> rows,
        IReadOnlyList<GatewayMapNode> nodes,
        RealtimeMapOptions options)
    {
        var loads = new Dictionary<Guid, (long Qps, long Blocked)>();

        foreach (var row in rows)
        {
            var node = FindNode(nodes, row.GatewayId);
            if (node is null)
            {
                continue;
            }

            var current = loads.GetValueOrDefault(node.Id);
            loads[node.Id] = (
                current.Qps + (long)Math.Round(row.Count),
                current.Blocked + (row.IsAttack ? (long)Math.Round(row.Count) : 0));
        }

        return nodes
            .Select(node =>
            {
                var load = loads.GetValueOrDefault(node.Id);
                return new RealtimeGatewayLoad(
                    node.Id.ToString(),
                    node.RegionLabel ?? node.Name,
                    [node.Longitude ?? options.DefaultLongitude, node.Latitude ?? options.DefaultLatitude],
                    load.Qps,
                    load.Blocked);
            })
            .OrderByDescending(x => x.Qps)
            .ToList();
    }

    private static GatewayMapNode? FindNode(IReadOnlyList<GatewayMapNode> nodes, string gatewayId)
    {
        if (nodes.Count == 0 || string.IsNullOrWhiteSpace(gatewayId))
        {
            return null;
        }

        if (Guid.TryParse(gatewayId, out var id))
        {
            var byId = nodes.FirstOrDefault(x => x.Id == id);
            if (byId is not null)
            {
                return byId;
            }
        }

        return nodes.FirstOrDefault(x =>
            string.Equals(x.Name, gatewayId, StringComparison.OrdinalIgnoreCase));
    }
}
