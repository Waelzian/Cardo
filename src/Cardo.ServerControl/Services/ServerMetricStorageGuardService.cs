using System.Text.Json;
using Cardo.Platform;
using Cardo.Platform.Health;
using Cardo.Platform.Observability;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 服务器遥测的容量守卫。ClickHouse TTL 只管时间，不管体积；
/// 两表总字节超过 <c>MaxBytes</c> 时从最旧分区开始清理，并受最小保留期约束。
/// </summary>
public sealed class ServerMetricStorageGuardService(
    ServerMetricClickHouseStore clickHouse,
    IOptionsMonitor<ServerTelemetryOptions> options,
    NpgsqlDataSource dataSource,
    IServiceScopeFactory scopeFactory,
    IClock clock,
    CardoMetrics metrics,
    BackgroundServiceHealthRegistry backgroundHealth,
    ILogger<ServerMetricStorageGuardService> logger) : BackgroundService
{
    private const string AdvisoryLockSql =
        "SELECT pg_try_advisory_lock(hashtext('cardo.server_telemetry.storage_guard'))";

    private const string AdvisoryUnlockSql =
        "SELECT pg_advisory_unlock(hashtext('cardo.server_telemetry.storage_guard'))";

    private const int MaxDropsPerCycle = 20;

    private int _lastWarningBand = -1;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(
            Math.Clamp(options.CurrentValue.Storage.GuardIntervalMinutes, 1, 1_440));
        var validity = interval + TimeSpan.FromMinutes(2);

        using var timer = new PeriodicTimer(interval);

        do
        {
            try
            {
                await GuardAsync(stoppingToken);
                backgroundHealth.Report("telemetry-storage-guard", true, null, validity);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                backgroundHealth.Report("telemetry-storage-guard", false, ex.Message, validity);
                logger.LogError(ex, "遥测容量守卫执行失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task GuardAsync(CancellationToken cancellationToken)
    {
        var current = options.CurrentValue;
        if (!current.WritesClickHouse || !current.Storage.Enabled)
        {
            return;
        }

        if (!clickHouse.IsConfigured)
        {
            logger.LogWarning("Store=clickhouse/dual 但 ClickHouse 未配置，容量守卫跳过。");
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var locked = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            AdvisoryLockSql,
            cancellationToken: cancellationToken));

        if (!locked)
        {
            return;
        }

        try
        {
            await GuardCoreAsync(current, cancellationToken);
        }
        finally
        {
            await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                AdvisoryUnlockSql,
                cancellationToken: CancellationToken.None));
        }
    }

    private async Task GuardCoreAsync(
        ServerTelemetryOptions current,
        CancellationToken cancellationToken)
    {
        var storage = await clickHouse.GetStorageAsync(cancellationToken);
        var maxBytes = Math.Max(1, current.Storage.MaxBytes);
        var warningBytes = maxBytes * Math.Clamp(current.Storage.WarningPercent, 50, 99) / 100;
        var criticalBytes = maxBytes * 95 / 100;
        var targetBytes = maxBytes * Math.Clamp(current.Storage.TargetPercent, 50, 99) / 100;
        var now = clock.UtcNow.UtcDateTime;

        metrics.SetGauge(
            "cardo_server_telemetry_storage_bytes",
            "Compressed bytes of server telemetry tables.",
            storage.TotalBytes);

        var band = storage.TotalBytes >= criticalBytes
            ? 2
            : storage.TotalBytes >= warningBytes ? 1 : 0;

        if (band != _lastWarningBand && band > 0)
        {
            await WriteAuditAsync(
                band == 2 ? "server.telemetry.storage_critical" : "server.telemetry.storage_warning",
                JsonSerializer.Serialize(new
                {
                    totalBytes = storage.TotalBytes,
                    maxBytes,
                    percent = Percent(storage.TotalBytes, maxBytes),
                }),
                cancellationToken);
        }

        _lastWarningBand = band;

        if (storage.TotalBytes <= targetBytes)
        {
            return;
        }

        logger.LogWarning(
            "遥测存储 {Total} 字节超过目标 {Target}（上限 {Max}），开始清理最旧分区。",
            storage.TotalBytes,
            targetBytes,
            maxBytes);

        var rawFloor = now.AddDays(-Math.Max(1, current.Storage.MinRawDays));
        var rollupFloor = now.AddDays(-Math.Max(1, current.Storage.MinRollupDays));
        var total = storage.TotalBytes;
        var dropped = 0;

        var candidates = storage.Partitions
            .Where(partition => partition.MaxTime < Floor(partition.Table, rawFloor, rollupFloor))
            .OrderBy(partition => partition.Table == "server_metric_samples" ? 0 : 1)
            .ThenBy(partition => partition.MinTime)
            .ToList();

        foreach (var partition in candidates)
        {
            if (total <= targetBytes || dropped >= MaxDropsPerCycle)
            {
                break;
            }

            try
            {
                await clickHouse.DropPartitionAsync(
                    partition.Table,
                    partition.PartitionId,
                    cancellationToken);

                total -= partition.Bytes;
                dropped++;

                metrics.Increment(
                    "cardo_server_telemetry_partition_dropped_total",
                    "Telemetry partitions dropped by the storage guard.",
                    ("table", partition.Table));

                await WriteAuditAsync(
                    "server.telemetry.partition_dropped",
                    JsonSerializer.Serialize(new
                    {
                        partition.Table,
                        partition.PartitionId,
                        partition.Bytes,
                        partition.MinTime,
                        partition.MaxTime,
                        remainingBytes = total,
                    }),
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(
                    ex,
                    "删除遥测分区失败：{Table}/{Partition}",
                    partition.Table,
                    partition.PartitionId);
            }
        }

        if (total > maxBytes)
        {
            await WriteAuditAsync(
                "server.telemetry.storage_exceeded",
                JsonSerializer.Serialize(new
                {
                    totalBytes = total,
                    maxBytes,
                    dropped,
                    reason = "min_retention_reached",
                }),
                cancellationToken);

            logger.LogError(
                "遥测存储清理后仍有 {Total} 字节，超过上限 {Max}；已触及最小保留期，请扩容或降低保留。",
                total,
                maxBytes);
        }
    }

    private static DateTime Floor(string table, DateTime rawFloor, DateTime rollupFloor)
        => table == "server_metric_samples" ? rawFloor : rollupFloor;

    private static long Percent(long value, long max)
        => max <= 0 ? 0 : (long)Math.Round(value * 100d / max);

    private async Task WriteAuditAsync(
        string action,
        string detail,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();

            await audit.WriteAsync(
                action,
                null,
                "storage-guard",
                "platform",
                null,
                detail,
                null,
                cancellationToken,
                actorType: "system");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "写遥测容量审计失败：{Action}", action);
        }
    }
}
