using Cardo.Shared.Abstractions;
using Dapper;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 每分钟把最近 5 分钟的 15s 原始样本聚合成 1min rollup。
/// 使用 ON CONFLICT 覆盖，面板重启或重复执行都不会重复累计。
/// </summary>
public sealed class ServerMetricRollupService(
    NpgsqlDataSource dataSource,
    IClock clock,
    ILogger<ServerMetricRollupService> logger) : BackgroundService
{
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
        WHERE sampled_at >= @from AND sampled_at < date_trunc('minute', now())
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

        do
        {
            try
            {
                await RollupAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "遥测 rollup 失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RollupAsync(CancellationToken cancellationToken)
    {
        var from = clock.UtcNow.UtcDateTime.AddMinutes(-5);

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var affected = await connection.ExecuteAsync(new CommandDefinition(
            RollupSql,
            new { from },
            cancellationToken: cancellationToken));

        if (affected > 0)
        {
            logger.LogDebug("遥测 rollup 写入 {Count} 行。", affected);
        }
    }
}
