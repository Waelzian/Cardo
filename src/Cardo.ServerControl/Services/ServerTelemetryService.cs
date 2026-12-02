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

/// <summary>服务器代理遥测：写入运行态表，并供管理面读取最新规格与采样序列。</summary>
public sealed class ServerTelemetryService(
    CardoDbContext db,
    ServerAgentRuntimeStore runtime)
{
    public async Task ReportAsync(
        Guid serverId,
        TelemetryReport report,
        CancellationToken cancellationToken)
    {
        var agent = new ServerAgentReport(
            Trim(report.AgentVersion, 50),
            Trim(report.Os, 50),
            Trim(report.Arch, 50),
            Trim(report.Kernel, 100),
            report.CpuCores,
            report.MemoryTotalBytes,
            JsonSerializer.Serialize(report.Capabilities),
            Trim(report.HostInstance, 200),
            Trim(report.LastError, 1000));

        var disks = JsonSerializer.Serialize(
            report.Disks.Select(x => new
            {
                mount = x.Mount,
                device = x.Device,
                totalBytes = x.TotalBytes,
                usedBytes = x.UsedBytes,
            }));

        var metrics = new ServerMetricReport(
            Finite(report.CpuPercent),
            report.MemoryUsedBytes,
            report.MemoryTotalBytes,
            Finite(report.Load1M),
            Finite(report.NetRxBytesSec),
            Finite(report.NetTxBytesSec),
            disks);

        await runtime.ReportAsync(serverId, agent, metrics, cancellationToken);
    }

    /// <summary>NaN/Infinity 能写入 double precision，但序列化会失败；入站统一归零。</summary>
    private static double Finite(double value) => double.IsFinite(value) ? value : 0;

    public async Task<ServerTelemetryResponse> GetAsync(
        Guid serverId,
        int limit,
        CancellationToken cancellationToken)
    {
        var exists = await db.Servers.AnyAsync(
            x => x.Id == serverId && x.DeletedAt == null,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        var agent = await runtime.GetAsync(serverId, cancellationToken);
        var samples = await runtime.GetRecentSamplesAsync(serverId, limit, cancellationToken);

        var status = agent is null
            ? null
            : new ServerAgentStatusResponse(
                agent.IsOnline ? "online" : "offline",
                agent.AgentVersion,
                agent.Os,
                agent.Arch,
                agent.Kernel,
                agent.CpuCores,
                agent.MemoryTotalBytes,
                agent.HostInstance,
                ServerTime.ToOffset(agent.ConnectedAt),
                ServerTime.ToOffset(agent.LastHeartbeatAt),
                agent.LastError);

        return new ServerTelemetryResponse(
            status,
            samples.Select(x => new ServerMetricSampleResponse(
                ServerTime.ToOffset(x.SampledAt),
                x.CpuPercent,
                x.MemoryUsedBytes,
                x.MemoryTotalBytes,
                x.Load1m,
                x.NetRxBytesSec,
                x.NetTxBytesSec,
                x.Disks)).ToList());
    }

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
