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

public sealed partial class ServerTelemetryService
{
    public async Task<ServerTelemetryResponse> GetAsync(
        Guid serverId,
        string? windowKey,
        CancellationToken cancellationToken)
    {
        var serverStatus = await db.Servers
            .Where(x => x.Id == serverId && x.DeletedAt == null)
            .Select(x => x.Status)
            .FirstOrDefaultAsync(cancellationToken);

        if (serverStatus is null)
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        var window = ServerTelemetryWindow.Parse(windowKey);
        var to = clock.UtcNow.UtcDateTime;
        var from = to - window.Span;

        var agent = await runtime.GetAsync(serverId, cancellationToken);
        var samples = await metrics.GetSamplesAsync(
            serverId,
            from,
            to,
            window.Key is "6h" or "24h",
            cancellationToken);
        var latest = await metrics.GetLatestAsync(serverId, cancellationToken);

        var status = agent is null
            ? null
            : new ServerAgentStatusResponse(
                !agent.IsOnline || serverStatus != ServerStatuses.Active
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
                ServerCapabilityMapping.Available(agent.Capabilities, agent.CapabilityManifest),
                agent.DockerAvailable,
                agent.DockerVersion,
                agent.DockerApiVersion,
                agent.DockerOs,
                ServerCapabilitySupport.Parse(agent.CapabilityManifest));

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
        // 轮询即视为“正在查看”，续约后 ReportAsync 才会继续写入实时窗口。
        live.TouchViewer(serverId);

        // 重连补发可能带来重复/乱序样点；先按时间排序去重，再做 15s 滑动窗口。
        var rows = live.Snapshot(serverId)
            .GroupBy(x => x.SampledAt)
            .OrderBy(group => group.Key)
            .Select(group => ServerMetricMapping.FromRow(group.Last()))
            .ToList();

        // 实时网络吞吐用 15s 滑动窗口：1s 间隔对心跳/遥测批量这类突发流量会呈现锯齿尖刺。
        return ApplyDerivedNetworkRates(rows, smoothingSamples: 15);
    }

    /// <summary>
    /// 用累计计数器按相邻样点间隔推导吞吐，而不是直接用代理的 1 秒瞬时值。
    /// 历史窗口只有 15s/1min 样点，瞬时值会大量为 0；按间隔求平均才与图表含义一致。
    /// </summary>
    private static List<ServerMetricSampleResponse> ApplyDerivedNetworkRates(
        IReadOnlyList<ServerMetricPoint> rows,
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
        ServerMetricPoint row,
        ServerMetricPoint? previous)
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

        // 代理重启或计数器回绕时差值为负：无法得知该区间吞吐，记 0 而不是沿用瞬时值。
        if (row.NetRxBytesTotal < previous.NetRxBytesTotal
            || row.NetTxBytesTotal < previous.NetTxBytesTotal)
        {
            return sample with { NetRxBytesSec = 0, NetTxBytesSec = 0 };
        }

        return sample with
        {
            NetRxBytesSec = (row.NetRxBytesTotal - previous.NetRxBytesTotal) / seconds,
            NetTxBytesSec = (row.NetTxBytesTotal - previous.NetTxBytesTotal) / seconds,
        };
    }

    private static ServerMetricSampleResponse ToSample(ServerMetricPoint row)
        => new(
            ServerTime.ToOffset(row.SampledAt),
            row.CpuPercent,
            row.MemoryUsedBytes,
            row.MemoryTotalBytes,
            row.MemoryAvailableBytes,
            row.SwapUsedBytes,
            row.Load1m,
            row.Load5m,
            row.Load15m,
            row.Disks,
            row.DiskIoReadBytes,
            row.DiskIoWriteBytes,
            row.NetRxBytesTotal,
            row.NetTxBytesTotal,
            row.NetRxBytesSec,
            row.NetTxBytesSec,
            row.UptimeSeconds,
            row.ProcessCount);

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
