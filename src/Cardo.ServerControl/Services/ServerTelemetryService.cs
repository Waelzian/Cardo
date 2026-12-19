using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Observability;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>服务器代理遥测：校验/派生样本后入队，由 worker 批量落库；读取在 Observer 与 PostgreSQL 间切换。</summary>
public sealed partial class ServerTelemetryService(
    CardoDbContext db,
    ServerAgentRuntimeStore runtime,
    ServerLiveTelemetryBuffer live,
    IServerMetricReader metrics,
    ServerMetricObserverStore observerStore,
    ServerTelemetryIngestQueue ingest,
    ServerAgentStateBuffer agentStates,
    ServerAgentCapabilityBuffer capabilityBuffer,
    ServerMetricRateBaselineStore rateBaselines,
    IOptionsMonitor<ServerTelemetryOptions> options,
    IClock clock,
    CardoMetrics cardoMetrics)
{
    public async Task<ServerTelemetryReportResult> ReportAsync(
        Guid serverId,
        TelemetryBatch batch,
        CancellationToken cancellationToken)
    {
        var current = options.CurrentValue;
        var now = clock.UtcNow;

        var hardMax = Math.Clamp(current.HardMaxBatchSamples, 1, 1_000);
        if (batch.Samples.Count > hardMax)
        {
            return ServerTelemetryReportResult.Rejected("too_many_samples", now);
        }

        var futureLimit = now.AddSeconds(Math.Clamp(current.MaxFutureSkewSeconds, 0, 3_600));
        var pastLimit = now.AddSeconds(-Math.Clamp(current.MaxPastSampleSeconds, 60, 86_400));
        var parsed = new List<(TelemetrySample Sample, DateTime SampledAt)>(batch.Samples.Count);
        var droppedClockSkew = 0;

        foreach (var sample in batch.Samples)
        {
            if (!TryParseSampleTime(sample, now.UtcDateTime, out var sampledAt)
                || sampledAt > futureLimit.UtcDateTime
                || sampledAt < pastLimit.UtcDateTime)
            {
                // 超窗样本丢弃并照常确认，避免单个陈旧/未来样本导致整批永久被拒、Agent 无限重试。
                droppedClockSkew++;
                continue;
            }

            parsed.Add((sample, sampledAt));
        }

        if (droppedClockSkew > 0)
        {
            cardoMetrics.Add(
                "cardo_server_telemetry_dropped_total",
                "Telemetry samples dropped by validation.",
                "counter",
                droppedClockSkew,
                ("reason", "clock_skew"));
        }

        var legacy = string.IsNullOrEmpty(batch.AgentInstanceId);
        capabilityBuffer.TryGet(serverId, out var capability);
        var agent = new ServerAgentReport(
            Trim(batch.AgentVersion, 50),
            Trim(batch.Os, 50),
            Trim(batch.Arch, 50),
            Trim(batch.Kernel, 100),
            batch.CpuCores,
            batch.MemoryTotalBytes,
            ServerCapabilityMapping.SerializeAvailable(capability?.Json, SanitizeCapabilities(batch.Capabilities)),
            JsonSerializer.Serialize(SanitizeRoots(batch.FilesRoots)),
            Trim(batch.HostInstance, 200),
            Trim(batch.LastError, 1_000),
            batch.ReportIntervalSeconds > 0
                ? Math.Clamp((int)batch.ReportIntervalSeconds, 5, 60)
                : 5,
            batch.DockerAvailable,
            Trim(batch.DockerVersion, 100),
            Trim(batch.DockerApiVersion, 50),
            Trim(batch.DockerOs, 20),
            capability?.Json,
            capability?.ObservedAt,
            TouchHeartbeat: legacy);

        var rows = new List<ServerMetricRow>(parsed.Count);
        var persist = new List<ServerMetricReport>();

        // 落库的 15s 样点需要「间隔平均吞吐」，用内存中的上一落库样点推导。
        rateBaselines.TryGet(serverId, out var previous);
        var previousAt = previous?.SampledAt;
        var previousCounters = previous is null
            ? (Rx: 0L, Tx: 0L)
            : (Rx: previous.RxBytes, Tx: previous.TxBytes);
        var hasPrevious = previous is not null;
        var alignedOnly = batch.SampleIntervalMs < 15_000;

        foreach (var (sample, sampledAt) in parsed)
        {
            var disks = JsonSerializer.Serialize(sample.Disks.Take(16).Select(x => new
            {
                mount = TrimValue(x.Mount, 255),
                device = TrimValue(x.Device, 255),
                totalBytes = x.TotalBytes,
                usedBytes = x.UsedBytes,
            }));

            var networks = JsonSerializer.Serialize(sample.Networks.Take(32).ToDictionary(
                x => TrimValue(x.Key, 64) ?? "if",
                x => new { rxBytes = x.Value.RxBytes, txBytes = x.Value.TxBytes }));

            var row = new ServerMetricRow(
                0,
                serverId,
                sampledAt,
                Finite(sample.CpuUsedPercent),
                (long)sample.MemoryUsedBytes,
                (long)batch.MemoryTotalBytes,
                (long)sample.MemoryAvailableBytes,
                (long)sample.SwapUsedBytes,
                Finite(sample.Load1),
                Finite(sample.Load5),
                Finite(sample.Load15),
                Finite(sample.NetRxBytesSec),
                Finite(sample.NetTxBytesSec),
                (long)sample.DiskIoReadBytes,
                (long)sample.DiskIoWriteBytes,
                networks,
                disks,
                (long)sample.UptimeSeconds,
                (int)sample.ProcessCount);

            rows.Add(row);

            // v4 默认 15s 策略全部样本落库；查看租约 1s/旧代理只落 15s 对齐样本。
            var persistThis = !alignedOnly || sampledAt.Second % 15 == 0;
            if (!persistThis)
            {
                continue;
            }

            var canonicalAt = TruncateTo15Seconds(sampledAt);
            var (rx, tx) = ServerMetricMapping.SumNetworks(networks);
            var rxRate = 0d;
            var txRate = 0d;

            if (!hasPrevious)
            {
                rxRate = row.NetRxBytesSec;
                txRate = row.NetTxBytesSec;
            }
            else if (previousAt is { } previousTime)
            {
                var seconds = (canonicalAt - previousTime).TotalSeconds;
                if (seconds >= 0.5 && rx >= previousCounters.Rx && tx >= previousCounters.Tx)
                {
                    rxRate = (rx - previousCounters.Rx) / seconds;
                    txRate = (tx - previousCounters.Tx) / seconds;
                }
            }

            persist.Add(new ServerMetricReport(
                canonicalAt,
                row.CpuPercent,
                row.MemoryUsedBytes,
                row.MemoryTotalBytes,
                row.MemoryAvailableBytes,
                row.SwapUsedBytes,
                row.Load1m,
                row.Load5m,
                row.Load15m,
                rxRate,
                txRate,
                row.DiskIoReadBytes,
                row.DiskIoWriteBytes,
                row.Networks,
                row.Disks,
                row.UptimeSeconds,
                row.ProcessCount)
            {
                NetRxBytesTotal = rx,
                NetTxBytesTotal = tx,
                DiskMaxUsedPercent = MaxDiskPercent(sample),
            });

            previousAt = canonicalAt;
            previousCounters = (rx, tx);
            hasPrevious = true;
        }

        // 实时窗口只服务正在查看详情的服务器；无人查看时样本直接丢弃。
        if (rows.Count > 0 && live.IsWatched(serverId))
        {
            live.Append(serverId, rows);
        }

        agentStates.Set(serverId, agent);

        if (persist.Count > 0)
        {
            var persistBatch = new ServerTelemetrySampleBatch(serverId, persist);
            await ingest.EnqueueAsync(persistBatch, cancellationToken);
            var persisted = await persistBatch.Completion.Task.WaitAsync(cancellationToken);
            if (!persisted.Success)
            {
                return new ServerTelemetryReportResult(
                    "retry",
                    0,
                    0,
                    batch.PolicyRevision,
                    3_000,
                    now);
            }

            if (previousAt is { } baselineAt)
            {
                rateBaselines.Set(serverId, baselineAt, previousCounters.Rx, previousCounters.Tx);
            }
        }

        var maxSampleSeq = batch.Samples.Count == 0
            ? 0UL
            : batch.Samples.Max(x => x.Seq);
        return new ServerTelemetryReportResult(
            "accepted",
            batch.BatchSeq,
            maxSampleSeq,
            batch.PolicyRevision,
            0,
            now);
    }

    private static bool TryParseSampleTime(
        TelemetrySample sample,
        DateTime nowUtc,
        out DateTime sampledAt)
    {
        sampledAt = default;
        if (sample.SampledAtUnixMs <= 0)
        {
            return false;
        }

        try
        {
            sampledAt = DateTimeOffset.FromUnixTimeMilliseconds(sample.SampledAtUnixMs).UtcDateTime;
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static List<string> SanitizeCapabilities(IEnumerable<string> values)
        => values.Take(64).Select(value => TrimValue(value, 64)).OfType<string>().ToList();

    private static List<string> SanitizeRoots(IEnumerable<string> values)
        => values.Take(32).Select(value => TrimValue(value, 512)).OfType<string>().ToList();

    private static string? TrimValue(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private static DateTime TruncateTo15Seconds(DateTime utc)
    {
        const long intervalTicks = 15L * TimeSpan.TicksPerSecond;
        return new DateTime(utc.Ticks - utc.Ticks % intervalTicks, DateTimeKind.Utc);
    }

    private static double Finite(double value) => double.IsFinite(value) ? value : 0;

    private static double MaxDiskPercent(TelemetrySample sample)
        => sample.Disks.Count == 0
            ? 0
            : sample.Disks.Take(16).Max(disk => disk.TotalBytes > 0
                ? (double)disk.UsedBytes / disk.TotalBytes * 100
                : 0);
}
