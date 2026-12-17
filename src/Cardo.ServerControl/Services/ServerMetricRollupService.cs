using Cardo.Platform.Health;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 每分钟把水位线之后的 15s 原始样本聚合成 1min rollup；
/// 控制面停机后按水位线自动回补，单次最多推进 6 小时，用多次 tick 追上。
/// 使用 ON CONFLICT 覆盖，面板重启或重复执行都不会重复累计。
/// </summary>
public sealed class ServerMetricRollupService(
    NpgsqlDataSource dataSource,
    IOptions<ServerRetentionOptions> retention,
    IOptionsMonitor<ServerTelemetryOptions> telemetry,
    IClock clock,
    BackgroundServiceHealthRegistry backgroundHealth,
    ILogger<ServerMetricRollupService> logger) : BackgroundService
{
    /// <summary>没有任何 rollup 时的默认回看窗口。</summary>
    private static readonly TimeSpan InitialLookback = TimeSpan.FromHours(1);

    /// <summary>单次回补的时间上限，避免一次 tick 聚合过大量原始样本。</summary>
    private static readonly TimeSpan MaxCatchUp = TimeSpan.FromHours(6);

    /// <summary>
    /// 水位线之后继续重聚合的宽限期。全局水位线会随其他节点推进，
    /// 代理重连补发的旧样本必须靠这段重叠窗口重新入桶，否则会永久断点。
    /// </summary>
    private static readonly TimeSpan LateSampleGrace = TimeSpan.FromMinutes(5);

    // 原始样本只会保留 RawSampleDays；水位线查询带上时间下界即可按 bucket_at 分区裁剪，
    // 避免每分钟扫描 90 天的全部分钟桶。
    private const string WatermarkSql = """
        SELECT max(bucket_at)
        FROM server.server_metric_rollups
        WHERE bucket_at >= @lookbackFrom
        """;

    private const string RollupSql = """
        INSERT INTO server.server_metric_rollups (
            server_id, bucket_at, cpu_percent, memory_used_bytes, memory_total_bytes,
            memory_available_bytes, swap_used_bytes, load_1m, load_5m, load_15m,
            net_rx_bytes_sec, net_tx_bytes_sec, disk_io_read_bytes, disk_io_write_bytes,
            networks, disks, uptime_seconds, process_count)
        SELECT
            server_id,
            date_trunc('minute', sampled_at) AS bucket_at,
            avg(cpu_percent),
            avg(memory_used_bytes)::bigint,
            max(memory_total_bytes)::bigint,
            avg(memory_available_bytes)::bigint,
            avg(swap_used_bytes)::bigint,
            avg(load_1m),
            avg(load_5m),
            avg(load_15m),
            avg(net_rx_bytes_sec),
            avg(net_tx_bytes_sec),
            max(disk_io_read_bytes)::bigint,
            max(disk_io_write_bytes)::bigint,
            (array_agg(networks ORDER BY sampled_at DESC))[1],
            (array_agg(disks ORDER BY sampled_at DESC))[1],
            max(uptime_seconds)::bigint,
            avg(process_count)::integer
        FROM server.server_metric_samples
        WHERE sampled_at >= @from
          AND sampled_at < LEAST(@to, date_trunc('minute', now()))
        GROUP BY server_id, bucket_at
        ON CONFLICT (server_id, bucket_at) DO UPDATE SET
            cpu_percent = EXCLUDED.cpu_percent,
            memory_used_bytes = EXCLUDED.memory_used_bytes,
            memory_total_bytes = EXCLUDED.memory_total_bytes,
            memory_available_bytes = EXCLUDED.memory_available_bytes,
            swap_used_bytes = EXCLUDED.swap_used_bytes,
            load_1m = EXCLUDED.load_1m,
            load_5m = EXCLUDED.load_5m,
            load_15m = EXCLUDED.load_15m,
            net_rx_bytes_sec = EXCLUDED.net_rx_bytes_sec,
            net_tx_bytes_sec = EXCLUDED.net_tx_bytes_sec,
            disk_io_read_bytes = EXCLUDED.disk_io_read_bytes,
            disk_io_write_bytes = EXCLUDED.disk_io_write_bytes,
            networks = EXCLUDED.networks,
            disks = EXCLUDED.disks,
            uptime_seconds = EXCLUDED.uptime_seconds,
            process_count = EXCLUDED.process_count
        """;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        var validity = TimeSpan.FromMinutes(3);

        do
        {
            try
            {
                await RollupAsync(stoppingToken);
                backgroundHealth.Report("telemetry-rollup", true, null, validity);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                backgroundHealth.Report("telemetry-rollup", false, ex.Message, validity);
                logger.LogError(ex, "遥测 rollup 失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RollupAsync(CancellationToken cancellationToken)
    {
        // Observer 模式下遥测不写 PostgreSQL，PostgreSQL rollup 不再推进。
        if (!telemetry.CurrentValue.WritesPostgresSamples)
        {
            return;
        }

        var now = clock.UtcNow.UtcDateTime;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        // 以最近一次已聚合的分钟桶为水位线；停机再久也会从断点接着补，而不是只看最近 5 分钟。
        // 超出原始样本保留期的缺口本来也无法回补，多留一天覆盖边界。
        var lookbackFrom = now.AddDays(
            -(Math.Clamp(retention.Value.RawSampleDays, 1, 365) + 1));

        var watermark = await connection.ExecuteScalarAsync<DateTime?>(new CommandDefinition(
            WatermarkSql,
            new { lookbackFrom },
            cancellationToken: cancellationToken));

        // 水位线回退一个宽限期：既保留对迟到样本的重聚合，又不会重复累计（ON CONFLICT 覆盖）。
        var from = (watermark ?? now - InitialLookback) - LateSampleGrace;

        // 从水位线向 now 方向分块推进：一次最多聚合 6 小时，缺口再大也不会跳过旧数据。
        var to = from + MaxCatchUp;

        if (to < now)
        {
            logger.LogInformation(
                "遥测 rollup 回补单次上限 {Hours} 小时，剩余缺口由后续批次继续追平。",
                MaxCatchUp.TotalHours);
        }

        var affected = await connection.ExecuteAsync(new CommandDefinition(
            RollupSql,
            new { from, to },
            cancellationToken: cancellationToken));

        if (affected > 0)
        {
            logger.LogDebug(
                "遥测 rollup 从 {From:o} 起写入 {Count} 行。",
                from,
                affected);
        }
    }
}
