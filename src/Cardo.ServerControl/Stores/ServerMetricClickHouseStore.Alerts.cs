using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Stores;

public sealed partial class ServerMetricClickHouseStore
{
    private const int AlertIdChunk = 5_000;

    private static readonly IReadOnlyDictionary<string, string> AggregatedColumns =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["cpu_percent"] = "cpu_avg",
            ["memory_used_bytes"] = "memory_used_avg",
            ["memory_available_bytes"] = "memory_available_avg",
            ["swap_used_bytes"] = "swap_used_avg",
            ["load_1m"] = "load_1m_avg",
            ["load_5m"] = "load_5m_avg",
            ["load_15m"] = "load_15m_avg",
            ["net_rx_bytes_sec"] = "net_rx_sec_avg",
            ["net_tx_bytes_sec"] = "net_tx_sec_avg",
            ["process_count"] = "process_count_avg",
        };

    public async Task<IReadOnlyDictionary<Guid, List<ServerMetricPointValue>>> QueryRollupPointsAsync(
        IReadOnlyList<Guid> serverIds,
        AlertMetricDefinition metric,
        int limit,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var result = new Dictionary<Guid, List<ServerMetricPointValue>>();
        if (serverIds.Count == 0)
        {
            return result;
        }

        var valueExpression = BuildValueExpression(metric);
        var take = Math.Clamp(limit, 1, 1_000);

        for (var offset = 0; offset < serverIds.Count; offset += AlertIdChunk)
        {
            var chunk = serverIds.Skip(offset).Take(AlertIdChunk).ToList();
            var ids = string.Join(',', chunk.Select(id => $"'{id:D}'"));

            var rows = await QueryRowsAsync(
                $$"""
                 SELECT
                     server_id,
                     toUnixTimestamp(bucket_at) * 1000 AS bucket_ms,
                     {{valueExpression}} AS value
                 FROM {{Database}}.server_metric_rollups
                 WHERE server_id IN ({{ids}})
                   AND bucket_at >= toDateTime64({from:UInt64}, 3)
                   AND bucket_at <= toDateTime64({to:UInt64}, 3)
                 GROUP BY server_id, bucket_at
                 ORDER BY server_id, bucket_at DESC
                 LIMIT {{take}} BY server_id
                 FORMAT JSONEachRow
                 """,
                new Dictionary<string, string?>
                {
                    ["param_from"] = ToUnixSeconds(from),
                    ["param_to"] = ToUnixSeconds(to),
                },
                cancellationToken);

            foreach (var row in rows)
            {
                if (!Guid.TryParse(GetString(row, "server_id"), out var serverId))
                {
                    continue;
                }

                var bucket = DateTimeOffset
                    .FromUnixTimeMilliseconds(GetLong(row, "bucket_ms"))
                    .UtcDateTime;

                if (!result.TryGetValue(serverId, out var points))
                {
                    points = [];
                    result[serverId] = points;
                }

                points.Add(new ServerMetricPointValue(serverId, bucket, GetDouble(row, "value")));
            }
        }

        return result;
    }

    private static string BuildValueExpression(AlertMetricDefinition metric)
    {
        if (metric.IsDiskPercent)
        {
            return "maxMerge(disk_max_used_percent_max)";
        }

        return AggregatedColumns.TryGetValue(metric.Column, out var column)
            ? $"avgMerge({column})"
            : throw BusinessErrorException.Invalid(
                "alert_metric_unsupported",
                $"告警指标 {metric.Key} 没有 ClickHouse 聚合列。");
    }
}
