using System.Globalization;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Stores;

public sealed record ClickHouseMetricPartition(
    string Table,
    string PartitionId,
    DateTime MinTime,
    DateTime MaxTime,
    long Bytes);

public sealed record ClickHouseMetricStorage(
    long TotalBytes,
    IReadOnlyList<ClickHouseMetricPartition> Partitions);

public sealed partial class ServerMetricClickHouseStore
{
    private static readonly HashSet<string> MetricTables = new(StringComparer.Ordinal)
    {
        "server_metric_samples",
        "server_metric_rollups",
    };

    private const string StorageSql = """
        SELECT
            table,
            partition_id,
            sum(bytes_on_disk) AS bytes
        FROM system.parts
        WHERE database = {db:String}
          AND active
          AND table IN ('server_metric_samples', 'server_metric_rollups')
        GROUP BY table, partition_id
        ORDER BY table, partition_id
        FORMAT JSONEachRow
        """;

    public async Task ProbeAsync(CancellationToken cancellationToken)
    {
        EnsureConfigured();

        await PostAsync(
            "SELECT 1 FORMAT JSONEachRow",
            BaseParameters(2_000, 1),
            useDdlAccount: false,
            2_000,
            cancellationToken);
    }

    public async Task<ClickHouseMetricStorage> GetStorageAsync(CancellationToken cancellationToken)
    {
        EnsureConfigured();

        var parameters = BaseParameters(ClickHouse.QueryTimeoutMs, 2);
        parameters["param_db"] = Database;

        var body = await PostAsync(
            StorageSql,
            parameters,
            useDdlAccount: false,
            ClickHouse.QueryTimeoutMs,
            cancellationToken);

        var partitions = new List<ClickHouseMetricPartition>();
        long total = 0;

        foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var document = System.Text.Json.JsonDocument.Parse(line);
            var row = document.RootElement;

            var table = GetString(row, "table");
            var partitionId = GetString(row, "partition_id");

            if (!MetricTables.Contains(table)
                || !DateTime.TryParseExact(
                    partitionId,
                    "yyyyMMdd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var day))
            {
                // 未知分区命名不参与自动删除；避免把新分区格式误判为过期数据。
                continue;
            }

            var bytes = GetLong(row, "bytes");
            total += bytes;

            partitions.Add(new ClickHouseMetricPartition(
                table,
                partitionId,
                day,
                day.AddDays(1),
                bytes));
        }

        return new ClickHouseMetricStorage(total, partitions);
    }

    public async Task DropPartitionAsync(
        string table,
        string partitionId,
        CancellationToken cancellationToken)
    {
        EnsureConfigured();

        if (!MetricTables.Contains(table))
        {
            throw BusinessErrorException.Invalid(
                "telemetry_partition_invalid",
                $"不允许清理未知遥测表 {table}。");
        }

        if (partitionId.Length is 0 or > 64
            || !partitionId.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            throw BusinessErrorException.Invalid(
                "telemetry_partition_invalid",
                "遥测分区标识不合法。");
        }

        var sql = $"ALTER TABLE {Database}.{table} DROP PARTITION ID '{partitionId}'";

        await PostAsync(
            sql,
            BaseParameters(ClickHouse.QueryTimeoutMs, 2, readOnly: false),
            useDdlAccount: true,
            ClickHouse.QueryTimeoutMs,
            cancellationToken);
    }

}
