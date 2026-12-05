using Cardo.Observability.RealtimeMap.Geo;
using Cardo.Shared;

namespace Cardo.Observability.RealtimeMap.Traffic;

/// <summary>把聚合结果组装成 SSE 帧；Geo 解析失败的行计入 unresolved，不生成飞线。</summary>
internal static class RealtimeTrafficFrameBuilder
{
    public static RealtimeTrafficFrame Build(
        DateTimeOffset now,
        IReadOnlyList<RealtimeTrafficRow> rows,
        RealtimeTrafficTotals totals,
        IReadOnlyList<GatewayMapNode> nodes,
        RealtimeMapOptions options,
        GeoIpResolver geo)
    {
        var arcs = new List<RealtimeTrafficArc>(rows.Count);
        var unresolved = 0;
        var limit = Math.Clamp(options.TopArcs, 1, 500);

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
                node?.EnvironmentId.ToString(),
                node?.RegionLabel ?? node?.Name ?? "未知网关",
                destination ?? [options.DefaultLongitude, options.DefaultLatitude],
                row.IsAttack,
                row.RejectReason,
                row.SamplePath,
                (long)Math.Round(row.Count)));
        }

        return new RealtimeTrafficFrame(
            now.ToUnixTimeSeconds(),
            now,
            totals.MinSampleRate is > 0 and < 0.999,
            false,
            new RealtimeTrafficSummary(
                (long)Math.Round(totals.Total),
                (long)Math.Round(totals.Blocked),
                arcs.Count,
                unresolved),
            arcs);
    }

    public static RealtimeTrafficFrame Degraded(DateTimeOffset now)
        => new(
            now.ToUnixTimeSeconds(),
            now,
            false,
            true,
            new RealtimeTrafficSummary(0, 0, 0, 0),
            []);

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
