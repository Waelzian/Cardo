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
    string? DockerOs,
    string? CapabilityManifest = null,
    DateTime? CapabilityObservedAt = null,
    bool TouchHeartbeat = true);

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
    int ProcessCount)
{
    /// <summary>网络累计计数器总和；由 networks JSON 汇总得到。</summary>
    public long NetRxBytesTotal { get; init; }

    public long NetTxBytesTotal { get; init; }

    public double DiskMaxUsedPercent { get; init; }
}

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
    string? DockerOs,
    string? CapabilityManifest = null,
    DateTime? CapabilityObservedAt = null);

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
public sealed partial class ServerAgentRuntimeStore(
    NpgsqlDataSource dataSource,
    IOptions<ServerOptions> options)
{
    private int OfflineAfterSeconds => Math.Clamp(options.Value.OfflineAfterSeconds, 5, 3600);

    // 心跳直接压到离线阈值之前，派生状态立即变为 offline；否则停用后仍会显示在线最多一个离线窗口。
    private const string MarkOfflineSql = """
        UPDATE server.server_agents
        SET last_error = @reason,
            last_heartbeat_at = now() - make_interval(secs =>
                (GREATEST(@offlineSeconds, COALESCE(report_interval_seconds, 5) * 3) + 1)::double precision)
        WHERE server_id = @serverId
        """;

    private const string SelectAgentSql = """
        SELECT server_id, agent_version, os, arch, kernel, cpu_cores,
               memory_total_bytes, capabilities, files_roots, host_instance, connected_at,
               last_heartbeat_at, last_error, report_interval_seconds,
               COALESCE(last_heartbeat_at > now() - make_interval(secs => GREATEST(@offlineSeconds, report_interval_seconds * 3)::double precision), false) AS is_online,
               COALESCE(docker_available, false) AS docker_available,
               docker_version, docker_api_version, docker_os,
               capability_manifest, capability_observed_at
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
        "\nORDER BY sampled_at DESC" +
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
        ORDER BY bucket_at DESC
        LIMIT @limit
        """;

    private const string SelectLatestSampleSql =
        "SELECT " + SampleColumns +
        "\nFROM server.server_metric_samples" +
        "\nWHERE server_id = @serverId" +
        "\nORDER BY sampled_at DESC" +
        "\nLIMIT 1";

    // 一条聚合查询同时给出总数/在线/离线/降级；停用与心跳过期的服务器都算离线。
    private const string SelectSummarySql = """
        SELECT
            count(*)::bigint AS total,
            count(*) FILTER (WHERE online)::bigint AS online,
            count(*) FILTER (WHERE online AND COALESCE(last_error, '') <> '')::bigint AS degraded,
            count(*) FILTER (WHERE NOT online)::bigint AS offline,
            (SELECT count(*)::bigint FROM server.server_commands WHERE status = 'pending_approval')
                AS pending_approvals
        FROM (
            SELECT
                COALESCE(
                    s.status = 'active'
                    AND a.last_heartbeat_at > now() - make_interval(secs =>
                        GREATEST(@offlineSeconds, COALESCE(a.report_interval_seconds, 5) * 3)::double precision),
                    false) AS online,
                a.last_error
            FROM server.servers s
            LEFT JOIN server.server_agents a ON a.server_id = s.id
            WHERE s.deleted_at IS NULL
        ) AS state
        """;

    public async Task MarkOfflineAsync(
        Guid serverId,
        string reason,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            MarkOfflineSql,
            new { serverId, reason, offlineSeconds = OfflineAfterSeconds },
            cancellationToken: cancellationToken));
    }

    public async Task<ServerAgentSnapshot?> GetAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        var rows = await GetManyAsync([serverId], cancellationToken);
        return rows.TryGetValue(serverId, out var agent) ? agent : null;
    }

    public async Task<ServerSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleAsync<ServerSummaryResponse>(new CommandDefinition(
            SelectSummarySql,
            new { offlineSeconds = OfflineAfterSeconds },
            cancellationToken: cancellationToken));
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

        // SQL 取最新 N 条（DESC），这里反转回时间升序供图表与速率推导使用。
        return rows.Reverse().ToList();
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
