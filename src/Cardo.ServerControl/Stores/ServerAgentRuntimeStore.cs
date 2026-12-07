using Cardo.ServerControl.Contracts;
using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.ServerControl.Stores;

public sealed record ServerAgentReport(
    string? AgentVersion,
    string? Os,
    string? Arch,
    string? Kernel,
    int CpuCores,
    long MemoryTotalBytes,
    string Capabilities,
    string FilesRoots,
    string? HostInstance,
    string? LastError,
    int ReportIntervalSeconds,
    bool DockerAvailable,
    string? DockerVersion,
    string? DockerApiVersion,
    string? DockerOs);

public sealed record ServerMetricReport(
    DateTime SampledAt,
    double CpuPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    long MemoryAvailableBytes,
    long SwapUsedBytes,
    double Load1m,
    double Load5m,
    double Load15m,
    double NetRxBytesSec,
    double NetTxBytesSec,
    long DiskIoReadBytes,
    long DiskIoWriteBytes,
    string Networks,
    string Disks,
    long UptimeSeconds,
    int ProcessCount);

public sealed record ServerAgentSnapshot(
    Guid ServerId,
    string? AgentVersion,
    string? Os,
    string? Arch,
    string? Kernel,
    int CpuCores,
    long MemoryTotalBytes,
    string Capabilities,
    string FilesRoots,
    string? HostInstance,
    DateTime? ConnectedAt,
    DateTime? LastHeartbeatAt,
    string? LastError,
    int ReportIntervalSeconds,
    bool IsOnline,
    bool DockerAvailable,
    string? DockerVersion,
    string? DockerApiVersion,
    string? DockerOs);

public sealed record ServerMetricRow(
    long Id,
    Guid ServerId,
    DateTime SampledAt,
    double CpuPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    long MemoryAvailableBytes,
    long SwapUsedBytes,
    double Load1m,
    double Load5m,
    double Load15m,
    double NetRxBytesSec,
    double NetTxBytesSec,
    long DiskIoReadBytes,
    long DiskIoWriteBytes,
    string Networks,
    string Disks,
    long UptimeSeconds,
    int ProcessCount);

/// <summary>
/// 服务器代理运行态（<c>server.server_agents</c>、<c>server.server_metric_samples</c>）。
/// 这两张表由 Dapper 独占，<see cref="Cardo.Data.CardoDbContext"/> 不映射；
/// 在线状态完全由心跳新鲜度派生，不再持久化 status 列。
/// 采样按批写入，避免逐样本事务。
/// </summary>
public sealed class ServerAgentRuntimeStore(
    NpgsqlDataSource dataSource,
    IOptions<ServerOptions> options)
{
    private int OfflineAfterSeconds => Math.Clamp(options.Value.OfflineAfterSeconds, 5, 3600);

    private const string UpsertAgentSql = """
        INSERT INTO server.server_agents (
            server_id, agent_version, os, arch, kernel, cpu_cores,
            memory_total_bytes, capabilities, files_roots, host_instance, connected_at,
            last_heartbeat_at, last_error, report_interval_seconds,
            docker_available, docker_version, docker_api_version, docker_os)
        SELECT
            @serverId, @agentVersion, @os, @arch, @kernel, @cpuCores,
            @memoryTotalBytes, @capabilities::jsonb, @filesRoots::jsonb, @hostInstance, now(),
            now(), @lastError, @reportIntervalSeconds,
            @dockerAvailable, @dockerVersion, @dockerApiVersion, @dockerOs
        WHERE EXISTS (
            SELECT 1 FROM server.servers s
            WHERE s.id = @serverId AND s.deleted_at IS NULL AND s.status = 'active')
        ON CONFLICT (server_id) DO UPDATE SET
            agent_version = EXCLUDED.agent_version,
            os = EXCLUDED.os,
            arch = EXCLUDED.arch,
            kernel = EXCLUDED.kernel,
            cpu_cores = EXCLUDED.cpu_cores,
            memory_total_bytes = EXCLUDED.memory_total_bytes,
            capabilities = EXCLUDED.capabilities,
            files_roots = EXCLUDED.files_roots,
            host_instance = EXCLUDED.host_instance,
            connected_at = CASE
                WHEN server.server_agents.last_heartbeat_at > now() - make_interval(secs => GREATEST(@offlineSeconds, server.server_agents.report_interval_seconds * 3)::double precision)
                    THEN server.server_agents.connected_at
                ELSE now()
            END,
            last_heartbeat_at = now(),
            last_error = EXCLUDED.last_error,
            report_interval_seconds = EXCLUDED.report_interval_seconds,
            docker_available = EXCLUDED.docker_available,
            docker_version = EXCLUDED.docker_version,
            docker_api_version = EXCLUDED.docker_api_version,
            docker_os = EXCLUDED.docker_os
        """;

    private const string InsertSamplesSql = """
        INSERT INTO server.server_metric_samples (
            server_id, sampled_at, cpu_percent, memory_used_bytes, memory_total_bytes,
            memory_available_bytes, swap_used_bytes, load_1m, load_5m, load_15m,
            net_rx_bytes_sec, net_tx_bytes_sec, disk_io_read_bytes, disk_io_write_bytes,
            networks, disks, uptime_seconds, process_count)
        SELECT
            @serverId, sample.sampled_at, sample.cpu_percent, sample.memory_used_bytes,
            sample.memory_total_bytes, sample.memory_available_bytes, sample.swap_used_bytes,
            sample.load_1m, sample.load_5m, sample.load_15m,
            sample.net_rx_bytes_sec, sample.net_tx_bytes_sec,
            sample.disk_io_read_bytes, sample.disk_io_write_bytes,
            sample.networks::jsonb, sample.disks::jsonb,
            sample.uptime_seconds, sample.process_count
        FROM UNNEST(
            @sampledAt::timestamptz[], @cpuPercent::double precision[],
            @memoryUsedBytes::bigint[], @memoryTotalBytes::bigint[],
            @memoryAvailableBytes::bigint[], @swapUsedBytes::bigint[],
            @load1m::double precision[], @load5m::double precision[], @load15m::double precision[],
            @netRxBytesSec::double precision[], @netTxBytesSec::double precision[],
            @diskIoReadBytes::bigint[], @diskIoWriteBytes::bigint[],
            @networks::text[], @disks::text[],
            @uptimeSeconds::bigint[], @processCount::integer[]
        ) AS sample(
            sampled_at, cpu_percent, memory_used_bytes, memory_total_bytes,
            memory_available_bytes, swap_used_bytes, load_1m, load_5m, load_15m,
            net_rx_bytes_sec, net_tx_bytes_sec, disk_io_read_bytes, disk_io_write_bytes,
            networks, disks, uptime_seconds, process_count)
        WHERE EXISTS (
            SELECT 1 FROM server.servers s
            WHERE s.id = @serverId AND s.deleted_at IS NULL AND s.status = 'active')
        ON CONFLICT (server_id, sampled_at) DO NOTHING
        """;

    private const string MarkOfflineSql = """
        UPDATE server.server_agents
        SET last_error = @reason
        WHERE server_id = @serverId
        """;

    private const string SelectAgentSql = """
        SELECT server_id, agent_version, os, arch, kernel, cpu_cores,
               memory_total_bytes, capabilities, files_roots, host_instance, connected_at,
               last_heartbeat_at, last_error, report_interval_seconds,
               COALESCE(last_heartbeat_at > now() - make_interval(secs => GREATEST(@offlineSeconds, report_interval_seconds * 3)::double precision), false) AS is_online,
               COALESCE(docker_available, false) AS docker_available,
               docker_version, docker_api_version, docker_os
        FROM server.server_agents
        WHERE server_id = ANY(@ids)
        """;

    private const string SampleColumns = """
        id, server_id, sampled_at, cpu_percent, memory_used_bytes,
        memory_total_bytes, memory_available_bytes, swap_used_bytes,
        load_1m, load_5m, load_15m, net_rx_bytes_sec, net_tx_bytes_sec,
        disk_io_read_bytes, disk_io_write_bytes, networks, disks,
        uptime_seconds, process_count
        """;

    private const string SelectSamplesSql =
        "SELECT " + SampleColumns +
        "\nFROM server.server_metric_samples" +
        "\nWHERE server_id = @serverId AND sampled_at >= @from AND sampled_at <= @to" +
        "\nORDER BY sampled_at ASC" +
        "\nLIMIT @limit";

    private const string SelectRollupSamplesSql = """
        SELECT
            0::bigint AS id,
            server_id,
            bucket_at AS sampled_at,
            cpu_percent, memory_used_bytes, memory_total_bytes,
            memory_available_bytes, swap_used_bytes,
            load_1m, load_5m, load_15m, net_rx_bytes_sec, net_tx_bytes_sec,
            disk_io_read_bytes, disk_io_write_bytes, networks, disks,
            uptime_seconds, process_count
        FROM server.server_metric_rollups
        WHERE server_id = @serverId AND bucket_at >= @from AND bucket_at <= @to
        ORDER BY bucket_at ASC
        LIMIT @limit
        """;

    private const string SelectLatestSampleSql =
        "SELECT " + SampleColumns +
        "\nFROM server.server_metric_samples" +
        "\nWHERE server_id = @serverId" +
        "\nORDER BY sampled_at DESC" +
        "\nLIMIT 1";

    public async Task ReportAsync(
        Guid serverId,
        ServerAgentReport agent,
        IReadOnlyList<ServerMetricReport> samples,
        CancellationToken cancellationToken)
    {
        if (samples.Count == 0)
        {
            await using var heartbeat = await dataSource.OpenConnectionAsync(cancellationToken);
            await UpsertAgentAsync(heartbeat, null, serverId, agent, cancellationToken);
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await UpsertAgentAsync(connection, transaction, serverId, agent, cancellationToken);

        await connection.ExecuteAsync(new CommandDefinition(
            InsertSamplesSql,
            new
            {
                serverId,
                sampledAt = samples.Select(x => x.SampledAt).ToArray(),
                cpuPercent = samples.Select(x => x.CpuPercent).ToArray(),
                memoryUsedBytes = samples.Select(x => x.MemoryUsedBytes).ToArray(),
                memoryTotalBytes = samples.Select(x => x.MemoryTotalBytes).ToArray(),
                memoryAvailableBytes = samples.Select(x => x.MemoryAvailableBytes).ToArray(),
                swapUsedBytes = samples.Select(x => x.SwapUsedBytes).ToArray(),
                load1m = samples.Select(x => x.Load1m).ToArray(),
                load5m = samples.Select(x => x.Load5m).ToArray(),
                load15m = samples.Select(x => x.Load15m).ToArray(),
                netRxBytesSec = samples.Select(x => x.NetRxBytesSec).ToArray(),
                netTxBytesSec = samples.Select(x => x.NetTxBytesSec).ToArray(),
                diskIoReadBytes = samples.Select(x => x.DiskIoReadBytes).ToArray(),
                diskIoWriteBytes = samples.Select(x => x.DiskIoWriteBytes).ToArray(),
                networks = samples.Select(x => x.Networks).ToArray(),
                disks = samples.Select(x => x.Disks).ToArray(),
                uptimeSeconds = samples.Select(x => x.UptimeSeconds).ToArray(),
                processCount = samples.Select(x => x.ProcessCount).ToArray(),
            },
            transaction,
            cancellationToken: cancellationToken));

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task UpsertAgentAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        Guid serverId,
        ServerAgentReport agent,
        CancellationToken cancellationToken)
    {
        await connection.ExecuteAsync(new CommandDefinition(
            UpsertAgentSql,
            new
            {
                serverId,
                agent.AgentVersion,
                agent.Os,
                agent.Arch,
                agent.Kernel,
                agent.CpuCores,
                agent.MemoryTotalBytes,
                agent.Capabilities,
                agent.FilesRoots,
                agent.HostInstance,
                agent.LastError,
                agent.ReportIntervalSeconds,
                offlineSeconds = OfflineAfterSeconds,
                agent.DockerAvailable,
                agent.DockerVersion,
                agent.DockerApiVersion,
                agent.DockerOs,
            },
            transaction,
            cancellationToken: cancellationToken));
    }

    public async Task MarkOfflineAsync(
        Guid serverId,
        string reason,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            MarkOfflineSql,
            new { serverId, reason },
            cancellationToken: cancellationToken));
    }

    public async Task<ServerAgentSnapshot?> GetAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var rows = await GetManyAsync([serverId], cancellationToken);
        return rows.TryGetValue(serverId, out var agent) ? agent : null;
    }

    public async Task<IReadOnlyDictionary<Guid, ServerAgentSnapshot>> GetManyAsync(
        IReadOnlyCollection<Guid> serverIds,
        CancellationToken cancellationToken)
    {
        if (serverIds.Count == 0)
        {
            return new Dictionary<Guid, ServerAgentSnapshot>();
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<ServerAgentSnapshot>(new CommandDefinition(
            SelectAgentSql,
            new { ids = serverIds.ToArray(), offlineSeconds = OfflineAfterSeconds },
            cancellationToken: cancellationToken));

        return rows.ToDictionary(x => x.ServerId);
    }

    public async Task<IReadOnlyList<ServerMetricRow>> GetSamplesAsync(
        Guid serverId,
        DateTime from,
        DateTime to,
        bool rollup,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<ServerMetricRow>(new CommandDefinition(
            rollup ? SelectRollupSamplesSql : SelectSamplesSql,
            new { serverId, from, to, limit = rollup ? 2000 : 4000 },
            cancellationToken: cancellationToken));

        return rows.ToList();
    }

    public async Task<ServerMetricRow?> GetLatestSampleAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QueryFirstOrDefaultAsync<ServerMetricRow>(new CommandDefinition(
            SelectLatestSampleSql,
            new { serverId },
            cancellationToken: cancellationToken));
    }
}
