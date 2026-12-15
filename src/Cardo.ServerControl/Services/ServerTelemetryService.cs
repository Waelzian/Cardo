using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>服务器代理遥测：校验/派生样本后入队，由 worker 批量落库；读取按配置切换 PG/CH。</summary>
public sealed partial class ServerTelemetryService(
    CardoDbContext db,
    ServerAgentRuntimeStore runtime,
    ServerLiveTelemetryBuffer live,
    IServerMetricReader metrics,
    ServerTelemetryIngestQueue ingest,
    ServerAgentStateBuffer agentStates,
    ServerMetricRateBaselineStore rateBaselines,
    IClock clock)
{
    public async Task ReportAsync(
        Guid serverId,
        TelemetryBatch batch,
        CancellationToken cancellationToken)
    {
        var agent = new ServerAgentReport(
            Trim(batch.AgentVersion, 50),
            Trim(batch.Os, 50),
            Trim(batch.Arch, 50),
            Trim(batch.Kernel, 100),
            batch.CpuCores,
            batch.MemoryTotalBytes,
            JsonSerializer.Serialize(batch.Capabilities),
            JsonSerializer.Serialize(batch.FilesRoots),
            Trim(batch.HostInstance, 200),
            Trim(batch.LastError, 1000),
            batch.ReportIntervalSeconds > 0
                ? Math.Clamp((int)batch.ReportIntervalSeconds, 5, 60)
                : 5,
            batch.DockerAvailable,
            Trim(batch.DockerVersion, 100),
            Trim(batch.DockerApiVersion, 50),
            Trim(batch.DockerOs, 20));

        var rows = new List<ServerMetricRow>(batch.Samples.Count);
        var persist = new List<ServerMetricReport>();

        // 落库的 15s 样点需要「间隔平均吞吐」，用内存中的上一落库样点推导。
        rateBaselines.TryGet(serverId, out var previous);
        var previousAt = previous?.SampledAt;
        var previousCounters = previous is null
            ? (Rx: 0L, Tx: 0L)
            : (Rx: previous.RxBytes, Tx: previous.TxBytes);
        var hasPrevious = previous is not null;

        foreach (var sample in batch.Samples)
        {
            var sampledAt = sample.SampledAtUnixMs > 0
                ? DateTimeOffset.FromUnixTimeMilliseconds(sample.SampledAtUnixMs).UtcDateTime
                : clock.UtcNow.UtcDateTime;

            var disks = JsonSerializer.Serialize(sample.Disks.Select(x => new
            {
                mount = x.Mount,
                device = x.Device,
                totalBytes = x.TotalBytes,
                usedBytes = x.UsedBytes,
            }));

            var networks = JsonSerializer.Serialize(sample.Networks.ToDictionary(
                x => x.Key,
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

            // 1s 样本只进内存；每 15 秒对齐的样本落库为原始分辨率。
            if (sampledAt.Second % 15 == 0)
            {
                var (rx, tx) = ServerMetricMapping.SumNetworks(networks);
                var rxRate = 0d;
                var txRate = 0d;

                if (!hasPrevious)
                {
                    // 首个样点没有基线，沿用代理的瞬时值（通常为 0）。
                    rxRate = row.NetRxBytesSec;
                    txRate = row.NetTxBytesSec;
                }
                else if (previousAt is { } previousTime)
                {
                    var seconds = (sampledAt - previousTime).TotalSeconds;
                    if (seconds >= 0.5 && rx >= previousCounters.Rx && tx >= previousCounters.Tx)
                    {
                        rxRate = (rx - previousCounters.Rx) / seconds;
                        txRate = (tx - previousCounters.Tx) / seconds;
                    }
                    // 计数器回绕/重连重放导致时长过短或差值为负时记 0，避免写入尖刺。
                }

                persist.Add(new ServerMetricReport(
                    sampledAt,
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

                previousAt = sampledAt;
                previousCounters = (rx, tx);
                hasPrevious = true;
            }
        }

        // 实时窗口只服务正在查看详情的服务器；无人查看时 1s 样本直接丢弃。
        if (live.IsWatched(serverId))
        {
            live.Append(serverId, rows);
        }

        agentStates.Set(serverId, agent);

        if (persist.Count > 0)
        {
            await ingest.EnqueueAsync(new ServerTelemetrySampleBatch(serverId, persist), cancellationToken);
            rateBaselines.Set(serverId, previousAt!.Value, previousCounters.Rx, previousCounters.Tx);
        }
    }

    /// <summary>NaN/Infinity 能写入 double precision，但序列化会失败；入站统一归零。</summary>
    private static double Finite(double value) => double.IsFinite(value) ? value : 0;

    private static double MaxDiskPercent(TelemetrySample sample)
        => sample.Disks.Count == 0
            ? 0
            : sample.Disks.Max(disk => disk.TotalBytes > 0
                ? (double)disk.UsedBytes / disk.TotalBytes * 100
                : 0);

}
