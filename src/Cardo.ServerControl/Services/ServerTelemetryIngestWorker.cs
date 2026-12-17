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
/// 遥测摄取 worker：每个 tick 推进 PostgreSQL 状态/样本与 Observer（VictoriaMetrics）样本。
/// 只有批次成功持久化后才回报成功给上报请求；失败由 Agent 保留缓冲后重试，不在服务端静默丢弃。
/// </summary>
public sealed partial class ServerTelemetryIngestWorker(
    ServerTelemetryIngestQueue queue,
    ServerAgentStateBuffer states,
    ServerMetricObserverStore observerStore,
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
    private readonly HashSet<string> _failingTargets = new(StringComparer.Ordinal);

    private DateTime _lastSamplePrune = DateTime.UtcNow;
    private TimeSpan _healthValidity = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(
            Math.Clamp(options.CurrentValue.Ingest.FlushIntervalMs, 250, 10_000));
        _healthValidity = TimeSpan.FromSeconds(Math.Clamp(interval.TotalSeconds * 5, 15, 120));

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
                        "遥测摄取队列深度 {Depth}，待写代理状态 {Agents}，模式 write={Store} read={ReadStore}。",
                        queue.Depth,
                        _pendingAgents.Count,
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

        var batches = DrainBatches(current.Ingest.MaxBatchesPerFlush);
        metrics.SetGauge(
            "cardo_server_telemetry_queue_depth",
            "Queued telemetry batches.",
            queue.Depth);

        if (batches.Count == 0 && _pendingAgents.Count == 0)
        {
            UpdateHealth();
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var runtime = scope.ServiceProvider.GetRequiredService<ServerAgentRuntimeStore>();

        if (batches.Count > 0)
        {
            await PersistBatchesAsync(batches, current, runtime, cancellationToken);
        }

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

        UpdateHealth();
    }

    private async Task PersistBatchesAsync(
        IReadOnlyList<ServerTelemetrySampleBatch> batches,
        ServerTelemetryOptions current,
        ServerAgentRuntimeStore runtime,
        CancellationToken cancellationToken)
    {
        var success = false;
        string? error = null;

        try
        {
            if (current.WritesObserver)
            {
                await WriteObserverAsync(batches, current, cancellationToken);
                MarkTargetHealthy("observer");
            }
            else
            {
                var samples = Flatten(batches);
                await runtime.InsertSamplesAsync(samples, cancellationToken);
                metrics.Add(
                    "cardo_server_telemetry_samples_written_total",
                    "Telemetry samples written.",
                    "counter",
                    samples.Count,
                    ("store", "postgres"));
                MarkTargetHealthy("postgres-samples");
            }

            success = true;
        }
        catch (Exception ex)
        {
            var target = current.WritesObserver ? "observer" : "postgres-samples";
            error = ex.Message;
            MarkTargetFailed(target, ex);
        }

        var result = new ServerTelemetryBatchResult(success, error);
        foreach (var batch in batches)
        {
            batch.Completion.TrySetResult(result);
        }
    }

    private void MarkTargetFailed(string target, Exception ex)
    {
        metrics.Increment(
            "cardo_server_telemetry_ingest_failures_total",
            "Telemetry ingest write failures.",
            ("target", target));
        if (_failingTargets.Add(target))
        {
            logger.LogWarning(ex, "遥测写入目标 {Target} 失败。", target);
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
