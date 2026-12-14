using System.Globalization;
using System.Text.Json;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Stores;

public sealed partial class ServerMetricClickHouseStore
{
    public async Task<IReadOnlyList<ServerMetricPoint>> GetSamplesAsync(
        Guid serverId,
        DateTime from,
        DateTime to,
        bool rollup,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var limit = rollup ? 2_000 : 4_000;
        var sql = rollup
            ? $$"""
              SELECT
                  toUnixTimestamp(bucket_at) * 1000 AS sampled_at_ms,
                  avgMerge(cpu_avg) AS cpu_percent,
                  toInt64(round(avgMerge(memory_used_avg))) AS memory_used_bytes,
                  toInt64(maxMerge(memory_total_max)) AS memory_total_bytes,
                  toInt64(round(avgMerge(memory_available_avg))) AS memory_available_bytes,
                  toInt64(round(avgMerge(swap_used_avg))) AS swap_used_bytes,
                  avgMerge(load_1m_avg) AS load_1m,
                  avgMerge(load_5m_avg) AS load_5m,
                  avgMerge(load_15m_avg) AS load_15m,
                  avgMerge(net_rx_sec_avg) AS net_rx_bytes_sec,
                  avgMerge(net_tx_sec_avg) AS net_tx_bytes_sec,
                  argMaxMerge(net_rx_total_latest) AS net_rx_bytes_total,
                  argMaxMerge(net_tx_total_latest) AS net_tx_bytes_total,
                  toInt64(maxMerge(disk_io_read_max)) AS disk_io_read_bytes,
                  toInt64(maxMerge(disk_io_write_max)) AS disk_io_write_bytes,
                  argMaxMerge(disks_latest) AS disks,
                  toInt64(maxMerge(uptime_seconds_max)) AS uptime_seconds,
                  toInt32(round(avgMerge(process_count_avg))) AS process_count
              FROM {{Database}}.server_metric_rollups
              WHERE server_id = {sid:UUID}
                AND bucket_at >= toDateTime64({from:UInt64}, 3)
                AND bucket_at <= toDateTime64({to:UInt64}, 3)
              GROUP BY bucket_at
              ORDER BY bucket_at ASC
              LIMIT {{limit}}
              FORMAT JSONEachRow
              """
            : $$"""
              SELECT
                  toUnixTimestamp64Milli(sampled_at) AS sampled_at_ms,
                  cpu_percent, memory_used_bytes, memory_total_bytes, memory_available_bytes,
                  swap_used_bytes, load_1m, load_5m, load_15m,
                  net_rx_bytes_sec, net_tx_bytes_sec,
                  net_rx_bytes_total, net_tx_bytes_total,
                  disk_io_read_bytes, disk_io_write_bytes, disks,
                  uptime_seconds, process_count
              FROM {{Database}}.server_metric_samples
              WHERE server_id = {sid:UUID}
                AND sampled_at >= toDateTime64({from:UInt64}, 3)
                AND sampled_at <= toDateTime64({to:UInt64}, 3)
              ORDER BY sampled_at ASC
              LIMIT {{limit}}
              FORMAT JSONEachRow
              """;

        var rows = await QueryRowsAsync(
            sql,
            new Dictionary<string, string?>
            {
                ["param_sid"] = serverId.ToString("D"),
                ["param_from"] = ToUnixSeconds(from),
                ["param_to"] = ToUnixSeconds(to),
            },
            cancellationToken);

        return rows.Select(ToPoint).ToList();
    }

    public async Task<ServerMetricPoint?> GetLatestAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var rows = await QueryRowsAsync(
            $$"""
             SELECT
                 toUnixTimestamp64Milli(sampled_at) AS sampled_at_ms,
                 cpu_percent, memory_used_bytes, memory_total_bytes, memory_available_bytes,
                 swap_used_bytes, load_1m, load_5m, load_15m,
                 net_rx_bytes_sec, net_tx_bytes_sec,
                 net_rx_bytes_total, net_tx_bytes_total,
                 disk_io_read_bytes, disk_io_write_bytes, disks,
                 uptime_seconds, process_count
             FROM {{Database}}.server_metric_samples
             WHERE server_id = {sid:UUID}
             ORDER BY sampled_at DESC
             LIMIT 1
             FORMAT JSONEachRow
             """,
            new Dictionary<string, string?> { ["param_sid"] = serverId.ToString("D") },
            cancellationToken);

        return rows.Count == 0 ? null : ToPoint(rows[0]);
    }

    private static string ToUnixSeconds(DateTime value)
        => new DateTimeOffset(value.ToUniversalTime()).ToUnixTimeSeconds()
            .ToString(CultureInfo.InvariantCulture);

    private async Task<List<JsonElement>> QueryRowsAsync(
        string sql,
        IReadOnlyDictionary<string, string?> parameters,
        CancellationToken cancellationToken)
    {
        var merged = BaseParameters(ClickHouse.QueryTimeoutMs, 4);
        foreach (var (key, value) in parameters)
        {
            merged[key] = value;
        }

        var body = await PostAsync(
            sql,
            merged,
            useDdlAccount: false,
            ClickHouse.QueryTimeoutMs,
            cancellationToken);

        var rows = new List<JsonElement>();

        foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var document = JsonDocument.Parse(line);
            rows.Add(document.RootElement.Clone());
        }

        return rows;
    }

    private static ServerMetricPoint ToPoint(JsonElement row)
        => new(
            DateTimeOffset.FromUnixTimeMilliseconds(GetLong(row, "sampled_at_ms")).UtcDateTime,
            GetDouble(row, "cpu_percent"),
            GetLong(row, "memory_used_bytes"),
            GetLong(row, "memory_total_bytes"),
            GetLong(row, "memory_available_bytes"),
            GetLong(row, "swap_used_bytes"),
            GetDouble(row, "load_1m"),
            GetDouble(row, "load_5m"),
            GetDouble(row, "load_15m"),
            GetDouble(row, "net_rx_bytes_sec"),
            GetDouble(row, "net_tx_bytes_sec"),
            GetLong(row, "net_rx_bytes_total"),
            GetLong(row, "net_tx_bytes_total"),
            GetLong(row, "disk_io_read_bytes"),
            GetLong(row, "disk_io_write_bytes"),
            ParseDisks(row),
            GetLong(row, "uptime_seconds"),
            (int)GetLong(row, "process_count"));

    private static IReadOnlyList<ServerDiskUsageResponse> ParseDisks(JsonElement row)
    {
        if (!row.TryGetProperty("disks", out var disks) || disks.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<ServerDiskUsageResponse>();

        foreach (var disk in disks.EnumerateArray())
        {
            if (disk.ValueKind != JsonValueKind.Array || disk.GetArrayLength() < 4)
            {
                continue;
            }

            var values = disk.EnumerateArray().ToArray();
            var total = ReadLong(values[2]);
            var used = ReadLong(values[3]);

            result.Add(new ServerDiskUsageResponse(
                ReadString(values[0]),
                ReadString(values[1]),
                total,
                used,
                total > 0 ? (double)used / total * 100 : 0));
        }

        return result;
    }

    private static string GetString(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) ? ReadString(value) : string.Empty;

    private static string ReadString(JsonElement value)
        => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            _ => string.Empty,
        };

    private static long GetLong(JsonElement row, string name)
        => row.TryGetProperty(name, out var value) ? ReadLong(value) : 0;

    private static long ReadLong(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return 0;
    }

    private static double GetDouble(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return 0;
    }
}
