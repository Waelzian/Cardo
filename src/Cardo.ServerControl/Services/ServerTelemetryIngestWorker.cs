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
/// 单例摄取 worker：把代理状态合并成一条 PostgreSQL 批量 UPSERT，
/// 把 15s 样本按批写入 PostgreSQL/ClickHouse。写入失败保留批次并重试，
/// 队列满时由上游 gRPC 形成背压，不静默丢样本。
/// </summary>
public sealed class ServerTelemetryIngestWorker(
    ServerTelemetryIngestQueue queue,
    ServerAgentStateBuffer states,
    ServerMetricClickHouseStore clickHouse,
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<ServerTelemetryOptions> options,
    CardoMetrics metrics,
    BackgroundServiceHealthRegistry backgroundHealth,
    ILogger<ServerTelemetryIngestWorker> logger) : BackgroundService
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RecentSampleRetention = TimeSpan.FromMinutes(30);

    // 代理重连会补发旧样点；PG 有 ON CONFLICT，ClickHouse 没有。
    // 进程内记住已成功写入的 (server, sampled_at)，避免重复计入分钟聚合。
    private readonly Dictionary<(Guid ServerId, DateTime SampledAt), DateTime> _recentSamples = new();

    private DateTime _lastSamplePrune = DateTime.UtcNow;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(
            Math.Clamp(options.CurrentValue.Ingest.FlushIntervalMs, 250, 10_000));

        using var timer = new PeriodicTimer(interval);
        var lastReport = DateTime.UtcNow;

        do
        {
            try
            {
                await FlushAsync(stoppingToken);
                backgroundHealth.Report("server-telemetry", true);

                if (DateTime.UtcNow - lastReport >= TimeSpan.FromMinutes(1))
                {
                    lastReport = DateTime.UtcNow;
                    logger.LogInformation(
                        "遥测摄取队列深度 {Depth}，模式 write={Store} read={ReadStore}。",
                        queue.Depth,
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
                backgroundHealth.Report("server-telemetry", false, ex.Message);
                logger.LogError(ex, "遥测摄取批次失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        var current = options.CurrentValue;
        var agentStates = states.Drain();
        var batches = DrainBatches(current.Ingest.MaxBatchesPerFlush);

        metrics.SetGauge(
            "cardo_server_telemetry_queue_depth",
            "Queued 15s telemetry batches.",
            queue.Depth);

        if (agentStates.Count == 0 && batches.Count == 0)
        {
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var runtime = scope.ServiceProvider.GetRequiredService<ServerAgentRuntimeStore>();
        var samples = batches
            .SelectMany(batch => batch.Samples.Select(sample => (batch.ServerId, Sample: sample)))
            .ToList();

        var writePostgresSamples = current.WritesPostgresSamples;
        var writeClickHouse = current.WritesClickHouse;

        var stateDone = agentStates.Count == 0;
        var postgresSamplesDone = samples.Count == 0 || !writePostgresSamples;
        var clickHouseDone = samples.Count == 0 || !writeClickHouse;
        var dedupToken = Guid.NewGuid().ToString("N");

        while (!(stateDone && postgresSamplesDone && clickHouseDone))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!stateDone)
            {
                try
                {
                    await runtime.UpsertAgentsAsync(agentStates, cancellationToken);
                    stateDone = true;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    metrics.Increment(
                        "cardo_server_telemetry_ingest_failures_total",
                        "Telemetry ingest write failures.",
                        ("target", "postgres-agents"));
                    logger.LogWarning(ex, "批量写入代理状态失败，将重试。");
                }
            }

            if (!postgresSamplesDone)
            {
                try
                {
                    await runtime.InsertSamplesAsync(samples, cancellationToken);
                    postgresSamplesDone = true;
                    metrics.Add(
                        "cardo_server_telemetry_samples_written_total",
                        "Telemetry samples written.",
                        "counter",
                        samples.Count,
                        ("store", "postgres"));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    metrics.Increment(
                        "cardo_server_telemetry_ingest_failures_total",
                        "Telemetry ingest write failures.",
                        ("target", "postgres-samples"));
                    logger.LogWarning(ex, "批量写入 PostgreSQL 遥测样本失败，将重试。");
                }
            }

            if (!clickHouseDone)
            {
                try
                {
                    if (!clickHouse.IsConfigured)
                    {
                        throw new InvalidOperationException("ClickHouse 未启用或未配置。");
                    }

                    var fresh = FilterNewSamples(samples);
                    var maxRows = Math.Max(1_000, current.Ingest.MaxRowsPerInsert);

                    for (var offset = 0; offset < fresh.Count; offset += maxRows)
                    {
                        var chunk = fresh.Skip(offset).Take(maxRows).ToList();
                        await clickHouse.InsertSamplesAsync(
                            chunk,
                            $"{dedupToken}-{offset}",
                            cancellationToken);
                        MarkInserted(chunk);
                    }

                    clickHouseDone = true;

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
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    metrics.Increment(
                        "cardo_server_telemetry_ingest_failures_total",
                        "Telemetry ingest write failures.",
                        ("target", "clickhouse"));
                    logger.LogWarning(ex, "批量写入 ClickHouse 遥测样本失败，将重试。");
                }
            }

            if (!(stateDone && postgresSamplesDone && clickHouseDone))
            {
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }

    private List<(Guid ServerId, ServerMetricReport Sample)> FilterNewSamples(
        IReadOnlyList<(Guid ServerId, ServerMetricReport Sample)> samples)
    {
        PruneRecentSamples();

        var result = new List<(Guid ServerId, ServerMetricReport Sample)>(samples.Count);
        var seen = new HashSet<(Guid ServerId, DateTime SampledAt)>();

        foreach (var item in samples)
        {
            var key = (item.ServerId, item.Sample.SampledAt);

            if (!_recentSamples.ContainsKey(key) && seen.Add(key))
            {
                result.Add(item);
            }
        }

        return result;
    }

    private void MarkInserted(IReadOnlyList<(Guid ServerId, ServerMetricReport Sample)> samples)
    {
        var now = DateTime.UtcNow;

        foreach (var item in samples)
        {
            _recentSamples[(item.ServerId, item.Sample.SampledAt)] = now;
        }
    }

    private void PruneRecentSamples()
    {
        var now = DateTime.UtcNow;
        if (now - _lastSamplePrune < TimeSpan.FromMinutes(1))
        {
            return;
        }

        _lastSamplePrune = now;
        var cutoff = now - RecentSampleRetention;

        foreach (var key in _recentSamples
                     .Where(pair => pair.Value < cutoff)
                     .Select(pair => pair.Key)
                     .ToList())
        {
            _recentSamples.Remove(key);
        }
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
