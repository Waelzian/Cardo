using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>服务器代理遥测：批量写入运行态与采样表，并维护 1s 实时内存窗口。</summary>
public sealed class ServerTelemetryService(
    CardoDbContext db,
    ServerAgentRuntimeStore runtime,
    ServerLiveTelemetryBuffer live,
    IClock clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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

        // 落库的 15s 样点需要「间隔平均吞吐」，用上一次落库样点的累计计数器推导。
        var previous = await runtime.GetLatestSampleAsync(serverId, cancellationToken);
        var previousAt = previous?.SampledAt;
        var previousCounters = previous is null ? (Rx: 0L, Tx: 0L) : SumNetworks(previous.Networks);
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
                var (rx, tx) = SumNetworks(networks);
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
                    row.ProcessCount));

                previousAt = sampledAt;
                previousCounters = (rx, tx);
                hasPrevious = true;
            }
        }

        live.Append(serverId, rows);
        await runtime.ReportAsync(serverId, agent, persist, cancellationToken);
    }

    /// <summary>NaN/Infinity 能写入 double precision，但序列化会失败；入站统一归零。</summary>
    private static double Finite(double value) => double.IsFinite(value) ? value : 0;

    public async Task<ServerTelemetryResponse> GetAsync(
        Guid serverId,
        string? windowKey,
        CancellationToken cancellationToken)
    {
        var exists = await db.Servers.AnyAsync(
            x => x.Id == serverId && x.DeletedAt == null,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        var window = ServerTelemetryWindow.Parse(windowKey);
        var to = clock.UtcNow.UtcDateTime;
        var from = to - window.Span;

        var agent = await runtime.GetAsync(serverId, cancellationToken);
        var samples = await runtime.GetSamplesAsync(
            serverId,
            from,
            to,
            window.Key is "6h" or "24h",
            cancellationToken);
        var latest = await runtime.GetLatestSampleAsync(serverId, cancellationToken);

        var status = agent is null
            ? null
            : new ServerAgentStatusResponse(
                !agent.IsOnline
                    ? "offline"
                    : string.IsNullOrWhiteSpace(agent.LastError) ? "online" : "degraded",
                agent.AgentVersion,
                agent.Os,
                agent.Arch,
                agent.Kernel,
                agent.CpuCores,
                agent.MemoryTotalBytes,
                agent.HostInstance,
                ServerTime.ToOffset(agent.ConnectedAt),
                ServerTime.ToOffset(agent.LastHeartbeatAt),
                agent.LastError,
                agent.ReportIntervalSeconds,
                ServerCommandSupport.ReadList(agent.FilesRoots),
                agent.DockerAvailable,
                agent.DockerVersion,
                agent.DockerApiVersion,
                agent.DockerOs);

        var bucketSeconds = window.Bucket is { } bucket
            ? (int)bucket.TotalSeconds
            : 15;

        var responses = ApplyDerivedNetworkRates(samples);
        var latestSample = latest is null
            ? null
            : samples.Count > 0 && latest.SampledAt == samples[^1].SampledAt
                ? responses[^1]
                : DeriveNetworkRates(latest, samples.Count > 0 ? samples[^1] : null);

        return new ServerTelemetryResponse(
            status,
            window.Key,
            ServerTime.ToOffset(from),
            ServerTime.ToOffset(to),
            bucketSeconds,
            latestSample,
            responses);
    }

    /// <summary>最近 15 分钟的 1s 实时序列；没有数据时返回空数组。</summary>
    public IReadOnlyList<ServerMetricSampleResponse> GetLive(Guid serverId)
    {
        // 重连补发可能带来重复/乱序样点；先按时间排序去重，再做 15s 滑动窗口。
        var rows = live.Snapshot(serverId)
            .GroupBy(x => x.SampledAt)
            .OrderBy(group => group.Key)
            .Select(group => group.Last())
            .ToList();

        // 实时网络吞吐用 15s 滑动窗口：1s 间隔对心跳/遥测批量这类突发流量会呈现锯齿尖刺。
        return ApplyDerivedNetworkRates(rows, smoothingSamples: 15);
    }

    /// <summary>
    /// 用累计计数器按相邻样点间隔推导吞吐，而不是直接用代理的 1 秒瞬时值。
    /// 历史窗口只有 15s/1min 样点，瞬时值会大量为 0；按间隔求平均才与图表含义一致。
    /// </summary>
    private static List<ServerMetricSampleResponse> ApplyDerivedNetworkRates(
        IReadOnlyList<ServerMetricRow> rows,
        int smoothingSamples = 1)
    {
        var result = new List<ServerMetricSampleResponse>(rows.Count);
        smoothingSamples = Math.Max(1, smoothingSamples);

        for (var index = 0; index < rows.Count; index++)
        {
            var current = rows[index];
            var previousIndex = Math.Max(0, index - smoothingSamples);
            result.Add(previousIndex == index
                ? ToSample(current)
                : DeriveNetworkRates(current, rows[previousIndex]));
        }

        return result;
    }

    private static ServerMetricSampleResponse DeriveNetworkRates(
        ServerMetricRow row,
        ServerMetricRow? previous)
    {
        var sample = ToSample(row);

        if (previous is null)
        {
            return sample;
        }

        var seconds = (row.SampledAt - previous.SampledAt).TotalSeconds;

        // 同一秒内的重复样点/重连补发会产生极小的分母；跳过，避免算出天文数字的尖刺。
        if (seconds < 0.5)
        {
            return sample with { NetRxBytesSec = 0, NetTxBytesSec = 0 };
        }

        var (rx, tx) = SumNetworks(row.Networks);
        var (previousRx, previousTx) = SumNetworks(previous.Networks);

        // 代理重启或计数器回绕时差值为负：无法得知该区间吞吐，记 0 而不是沿用瞬时值。
        if (rx < previousRx || tx < previousTx)
        {
            return sample with { NetRxBytesSec = 0, NetTxBytesSec = 0 };
        }

        return sample with
        {
            NetRxBytesSec = (rx - previousRx) / seconds,
            NetTxBytesSec = (tx - previousTx) / seconds,
        };
    }

    private static ServerMetricSampleResponse ToSample(ServerMetricRow row)
    {
        var (rx, tx) = SumNetworks(row.Networks);

        return new(
            ServerTime.ToOffset(row.SampledAt),
            row.CpuPercent,
            row.MemoryUsedBytes,
            row.MemoryTotalBytes,
            row.MemoryAvailableBytes,
            row.SwapUsedBytes,
            row.Load1m,
            row.Load5m,
            row.Load15m,
            ParseDisks(row.Disks),
            row.DiskIoReadBytes,
            row.DiskIoWriteBytes,
            rx,
            tx,
            row.NetRxBytesSec,
            row.NetTxBytesSec,
            row.UptimeSeconds,
            row.ProcessCount);
    }

    private static IReadOnlyList<ServerDiskUsageResponse> ParseDisks(string json)
    {
        try
        {
            var items = JsonSerializer.Deserialize<List<DiskPayload>>(json, JsonOptions) ?? [];
            return items
                .Select(item => new ServerDiskUsageResponse(
                    item.Mount ?? string.Empty,
                    item.Device ?? string.Empty,
                    item.TotalBytes,
                    item.UsedBytes,
                    item.TotalBytes > 0 ? (double)item.UsedBytes / item.TotalBytes * 100 : 0))
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static (long Rx, long Tx) SumNetworks(string json)
    {
        try
        {
            var networks = JsonSerializer.Deserialize<Dictionary<string, NetworkPayload>>(json, JsonOptions);
            if (networks is null)
            {
                return (0, 0);
            }

            ulong rx = 0;
            ulong tx = 0;

            foreach (var item in networks.Values)
            {
                rx += item.RxBytes;
                tx += item.TxBytes;
            }

            return ((long)Math.Min(rx, long.MaxValue), (long)Math.Min(tx, long.MaxValue));
        }
        catch (JsonException)
        {
            return (0, 0);
        }
    }

    private sealed record DiskPayload(string? Mount, string? Device, long TotalBytes, long UsedBytes);

    private sealed record NetworkPayload(ulong RxBytes, ulong TxBytes);

    private static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
