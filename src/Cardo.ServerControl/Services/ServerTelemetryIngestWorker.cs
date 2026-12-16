using Cardo.Platform.Health;
using Cardo.Platform.Observability;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Stores;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 遥测摄取 worker：每个 tick 推进 PostgreSQL 状态/样本与 ClickHouse 样本，
/// 各目标独立重试、有界排队，任一目标失败都不阻塞其他目标与节点心跳。
/// </summary>
public sealed partial class ServerTelemetryIngestWorker(
    ServerTelemetryIngestQueue queue,
    ServerAgentStateBuffer states,
    ServerMetricClickHouseStore clickHouse,
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<ServerTelemetryOptions> options,
    CardoMetrics metrics,
    BackgroundServiceHealthRegistry backgroundHealth,
    ILogger<ServerTelemetryIngestWorker> logger) : BackgroundService
{
    private static readonly TimeSpan RecentSampleRetention = TimeSpan.FromMinutes(10);
    private const int MaxRecentSamples = 500_000;

    private readonly Dictionary<(Guid ServerId, DateTime SampledAt), DateTime> _recentSamples = new();
    private readonly Dictionary<Guid, ServerAgentReport> _pendingAgents = new();
    private readonly List<ServerTelemetrySampleBatch> _pendingPostgres = new();
    private readonly List<ServerTelemetrySampleBatch> _pendingClickHouse = new();
    private readonly HashSet<string> _failingTargets = new(StringComparer.Ordinal);

    private DateTime _lastSamplePrune = DateTime.UtcNow;
    private TimeSpan _healthValidity = TimeSpan.FromSeconds(15);
    private int _pendingCap = 20_000;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(
            Math.Clamp(options.CurrentValue.Ingest.FlushIntervalMs, 250, 10_000));
        _healthValidity = TimeSpan.FromSeconds(Math.Clamp(interval.TotalSeconds * 5, 15, 120));
        _pendingCap = Math.Clamp(options.CurrentValue.Ingest.QueueCapacity, 256, 500_000);

        using var timer = new PeriodicTimer(interval);
        backgroundHealth.Report("server-telemetry", true, null, _healthValidity);
        var lastReport = DateTime.UtcNow;

        do
        {
            try
            {
                await FlushOnceAsync(stoppingToken);

                if (DateTime.UtcNow - lastReport >= TimeSpan.FromMinutes(1))
                {
                    lastReport = DateTime.UtcNow;
                    logger.LogInformation(
                        "遥测摄取队列深度 {Depth}，待写样本批次 {Postgres}/{ClickHouse}，模式 write={Store} read={ReadStore}。",
                        queue.Depth,
                        _pendingPostgres.Count,
                        _pendingClickHouse.Count,
                        options.CurrentValue.Store,
                        options.CurrentValue.ReadStore);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                backgroundHealth.Report("server-telemetry", false, ex.Message, _healthValidity);
                logger.LogError(ex, "遥测摄取循环异常。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task FlushOnceAsync(CancellationToken cancellationToken)
    {
        var current = options.CurrentValue;
        foreach (var (serverId, report) in states.Drain())
        {
            _pendingAgents[serverId] = report;
        }

        foreach (var batch in DrainBatches(current.Ingest.MaxBatchesPerFlush))
        {
            if (current.WritesPostgresSamples)
            {
                AddPending(_pendingPostgres, batch);
            }

            if (current.WritesClickHouse)
            {
                AddPending(_pendingClickHouse, batch);
            }
        }

        if (!current.WritesPostgresSamples)
        {
            _pendingPostgres.Clear();
        }

        if (!current.WritesClickHouse)
        {
            _pendingClickHouse.Clear();
        }

        metrics.SetGauge(
            "cardo_server_telemetry_queue_depth",
            "Queued telemetry batches.",
            queue.Depth);
        metrics.SetGauge(
            "cardo_server_telemetry_pending_batches",
            "Pending telemetry batches retained for retry.",
            _pendingPostgres.Count + _pendingClickHouse.Count);

        if (_pendingAgents.Count == 0 && _pendingPostgres.Count == 0 && _pendingClickHouse.Count == 0)
        {
            UpdateHealth();
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var runtime = scope.ServiceProvider.GetRequiredService<ServerAgentRuntimeStore>();

        if (_pendingAgents.Count > 0)
        {
            var snapshot = new Dictionary<Guid, ServerAgentReport>(_pendingAgents);
            try
            {
                await runtime.UpsertAgentsAsync(snapshot, cancellationToken);
                foreach (var key in snapshot.Keys)
                {
                    _pendingAgents.Remove(key);
                }

                MarkTargetHealthy("postgres-agents");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MarkTargetFailed("postgres-agents", ex);
            }
        }

        if (current.WritesPostgresSamples && _pendingPostgres.Count > 0)
        {
            var snapshot = new List<ServerTelemetrySampleBatch>(_pendingPostgres);
            var samples = Flatten(snapshot);
            try
            {
                await runtime.InsertSamplesAsync(samples, cancellationToken);
                _pendingPostgres.RemoveRange(0, snapshot.Count);
                metrics.Add(
                    "cardo_server_telemetry_samples_written_total",
                    "Telemetry samples written.",
                    "counter",
                    samples.Count,
                    ("store", "postgres"));
                MarkTargetHealthy("postgres-samples");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MarkTargetFailed("postgres-samples", ex);
            }
        }

        if (current.WritesClickHouse && _pendingClickHouse.Count > 0)
        {
            var snapshot = new List<ServerTelemetrySampleBatch>(_pendingClickHouse);
            try
            {
                await WriteClickHouseAsync(snapshot, current, cancellationToken);
                _pendingClickHouse.RemoveRange(0, snapshot.Count);
                MarkTargetHealthy("clickhouse");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MarkTargetFailed("clickhouse", ex);
            }
        }

        UpdateHealth();
    }

    private async Task WriteClickHouseAsync(
        IReadOnlyList<ServerTelemetrySampleBatch> batches,
        ServerTelemetryOptions current,
        CancellationToken cancellationToken)
    {
        if (!clickHouse.IsConfigured)
        {
            throw new InvalidOperationException("ClickHouse 未启用或未配置。");
        }

        var samples = Flatten(batches);
        var fresh = FilterNewSamples(samples);
        var maxRows = Math.Max(1_000, current.Ingest.MaxRowsPerInsert);
        var dedupToken = Guid.NewGuid().ToString("N");

        for (var offset = 0; offset < fresh.Count; offset += maxRows)
        {
            var chunk = fresh.Skip(offset).Take(maxRows).ToList();
            await clickHouse.InsertSamplesAsync(chunk, $"{dedupToken}-{offset}", cancellationToken);
            MarkInserted(chunk);
        }

        if (fresh.Count > 0)
        {
            metrics.Add(
                "cardo_server_telemetry_samples_written_total",
                "Telemetry samples written.",
                "counter",
                fresh.Count,
                ("store", "clickhouse"));
        }

        if (samples.Count > fresh.Count)
        {
            metrics.Add(
                "cardo_server_telemetry_samples_deduplicated_total",
                "Telemetry samples skipped as replayed duplicates.",
                "counter",
                samples.Count - fresh.Count,
                ("store", "clickhouse"));
        }
    }

    private void AddPending(List<ServerTelemetrySampleBatch> pending, ServerTelemetrySampleBatch batch)
    {
        if (pending.Count >= _pendingCap)
        {
            pending.RemoveAt(0);
            metrics.Increment(
                "cardo_server_telemetry_dropped_total",
                "Telemetry batches dropped due to bounded retry buffer.",
                ("reason", "retry_buffer_full"));
        }

        pending.Add(batch);
    }

    private void MarkTargetFailed(string target, Exception ex)
    {
        metrics.Increment(
            "cardo_server_telemetry_ingest_failures_total",
            "Telemetry ingest write failures.",
            ("target", target));
        if (_failingTargets.Add(target))
        {
            logger.LogWarning(ex, "遥测写入目标 {Target} 失败，将按 tick 独立重试。", target);
        }
    }

    private void MarkTargetHealthy(string target)
    {
        if (_failingTargets.Remove(target))
        {
            logger.LogInformation("遥测写入目标 {Target} 已恢复。", target);
        }
    }

    private void UpdateHealth()
    {
        if (_failingTargets.Count == 0)
        {
            backgroundHealth.Report("server-telemetry", true, null, _healthValidity);
            return;
        }

        backgroundHealth.Report(
            "server-telemetry",
            false,
            $"写入失败：{string.Join("、", _failingTargets.OrderBy(x => x, StringComparer.Ordinal))}",
            _healthValidity);
    }

    private List<ServerTelemetrySampleBatch> DrainBatches(int max)
    {
        var result = new List<ServerTelemetrySampleBatch>();
        var limit = Math.Clamp(max, 1, 100_000);

        while (result.Count < limit && queue.Reader.TryRead(out var batch))
        {
            result.Add(batch);
        }

        return result;
    }
}
