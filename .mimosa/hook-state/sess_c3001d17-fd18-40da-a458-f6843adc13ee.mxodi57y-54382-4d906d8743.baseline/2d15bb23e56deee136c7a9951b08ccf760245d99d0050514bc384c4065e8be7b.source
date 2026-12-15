using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 按天维护遥测分区：启动时补齐最近 2 天与未来 3 天，之后每天补齐一次。
/// 分区名固定为 <c>&lt;table&gt;_pYYYYMMDD</c>，保留任务按名称与日期删除。
/// </summary>
public sealed class ServerMetricPartitionService(
    NpgsqlDataSource dataSource,
    IOptionsMonitor<ServerTelemetryOptions> telemetry,
    IClock clock,
    ILogger<ServerMetricPartitionService> logger) : BackgroundService
{
    private static readonly string[] Tables = ["server_metric_samples", "server_metric_rollups"];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await EnsureAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));

        do
        {
            try
            {
                await EnsureAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "遥测分区维护失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task EnsureAsync(CancellationToken cancellationToken)
    {
        if (!telemetry.CurrentValue.WritesPostgresSamples)
        {
            return;
        }

        var today = clock.UtcNow.UtcDateTime.Date;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        foreach (var table in Tables)
        {
            for (var offset = -2; offset <= 3; offset++)
            {
                await CreatePartitionAsync(connection, table, today.AddDays(offset), cancellationToken);
            }
        }
    }

    private static async Task CreatePartitionAsync(
        NpgsqlConnection connection,
        string table,
        DateTime day,
        CancellationToken cancellationToken)
    {
        var name = $"{table}_p{day:yyyyMMdd}";
        var from = day.ToString("yyyy-MM-dd");
        var to = day.AddDays(1).ToString("yyyy-MM-dd");

        await using var command = connection.CreateCommand();
        command.CommandText =
            $"""
             CREATE TABLE IF NOT EXISTS server.{name}
             PARTITION OF server.{table}
             FOR VALUES FROM ('{from}') TO ('{to}')
             """;
        command.CommandTimeout = 30;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
