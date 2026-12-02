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
            Trim(batch.HostInstance, 200),
            Trim(batch.LastError, 1000),
            batch.ReportIntervalSeconds > 0
                ? Math.Clamp((int)batch.ReportIntervalSeconds, 5, 60)
                : 5);

        var rows = new List<ServerMetricRow>(batch.Samples.Count);
        var persist = new List<ServerMetricReport>();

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
                    row.NetRxBytesSec,
                    row.NetTxBytesSec,
                    row.DiskIoReadBytes,
                    row.DiskIoWriteBytes,
                    row.Networks,
                    row.Disks,
                    row.UptimeSeconds,
                    row.ProcessCount));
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
                agent.ReportIntervalSeconds);

        var bucketSeconds = window.Bucket is { } bucket
            ? (int)bucket.TotalSeconds
            : 15;

        return new ServerTelemetryResponse(
            status,
            window.Key,
            ServerTime.ToOffset(from),
            ServerTime.ToOffset(to),
            bucketSeconds,
            latest is null ? null : ToSample(latest),
            samples.Select(ToSample).ToList());
    }

    /// <summary>最近 15 分钟的 1s 实时序列；没有数据时返回空数组。</summary>
    public IReadOnlyList<ServerMetricSampleResponse> GetLive(Guid serverId)
        => live.Snapshot(serverId).Select(ToSample).ToList();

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
