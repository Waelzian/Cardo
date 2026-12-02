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
    string? HostInstance,
    string? LastError);

public sealed record ServerMetricReport(
    double CpuPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    double Load1m,
    double NetRxBytesSec,
    double NetTxBytesSec,
    string Disks);

public sealed record ServerAgentSnapshot(
    Guid ServerId,
    string Status,
    string? AgentVersion,
    string? Os,
    string? Arch,
    string? Kernel,
    int CpuCores,
    long MemoryTotalBytes,
    string Capabilities,
    string? HostInstance,
    DateTime? ConnectedAt,
    DateTime? LastHeartbeatAt,
    string? LastError,
    bool IsOnline);

public sealed record ServerMetricRow(
    long Id,
    Guid ServerId,
    DateTime SampledAt,
    double CpuPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    double Load1m,
    double NetRxBytesSec,
    double NetTxBytesSec,
    string Disks);

/// <summary>
/// 服务器代理运行态（<c>server.server_agents</c>、<c>server.server_metric_samples</c>）。
/// 这两张表由 Dapper 独占，<see cref="Cardo.Data.CardoDbContext"/> 不映射；
/// 心跳写入用单条 UPSERT，采样与过期清理在同一连接、同一事务内完成。
/// 在线判定与 <c>connected_at</c> 推导都以数据库 <c>now()</c> 为准，避免面板与数据库时钟漂移。
/// </summary>
public sealed class ServerAgentRuntimeStore(
    NpgsqlDataSource dataSource,
    IOptions<ServerOptions> options)
{
    private static readonly TimeSpan SampleRetention = TimeSpan.FromHours(24);

    private int OfflineAfterSeconds => Math.Clamp(options.Value.OfflineAfterSeconds, 5, 3600);

    private const string UpsertAgentSql = """
        INSERT INTO server.server_agents (
            server_id, status, agent_version, os, arch, kernel, cpu_cores,
            memory_total_bytes, capabilities, host_instance, connected_at,
            last_heartbeat_at, last_error)
        VALUES (
            @serverId, 'online', @agentVersion, @os, @arch, @kernel, @cpuCores,
            @memoryTotalBytes, @capabilities::jsonb, @hostInstance, now(),
            now(), @lastError)
        ON CONFLICT (server_id) DO UPDATE SET
            status = 'online',
            agent_version = EXCLUDED.agent_version,
            os = EXCLUDED.os,
            arch = EXCLUDED.arch,
            kernel = EXCLUDED.kernel,
            cpu_cores = EXCLUDED.cpu_cores,
            memory_total_bytes = EXCLUDED.memory_total_bytes,
            capabilities = EXCLUDED.capabilities,
            host_instance = EXCLUDED.host_instance,
            connected_at = CASE
                WHEN server.server_agents.last_heartbeat_at > now() - make_interval(secs => @offlineSeconds)
                    THEN server.server_agents.connected_at
                ELSE now()
            END,
            last_heartbeat_at = now(),
            last_error = EXCLUDED.last_error
        """;

    private const string InsertSampleSql = """
        INSERT INTO server.server_metric_samples (
            server_id, sampled_at, cpu_percent, memory_used_bytes, memory_total_bytes,
            load_1m, net_rx_bytes_sec, net_tx_bytes_sec, disks)
        VALUES (
            @serverId, now(), @cpuPercent, @memoryUsedBytes, @memoryTotalBytes,
            @load1m, @netRxBytesSec, @netTxBytesSec, @disks::jsonb)
        """;

    private const string DeleteExpiredSamplesSql = """
        DELETE FROM server.server_metric_samples
        WHERE server_id = @serverId AND sampled_at < now() - @retention
        """;

    private const string SelectAgentSql = """
        SELECT server_id, status, agent_version, os, arch, kernel, cpu_cores,
               memory_total_bytes, capabilities, host_instance, connected_at,
               last_heartbeat_at, last_error,
               COALESCE(last_heartbeat_at > now() - make_interval(secs => @offlineSeconds), false) AS is_online
        FROM server.server_agents
        WHERE server_id = ANY(@ids)
        """;

    private const string MarkOfflineSql = """
        UPDATE server.server_agents
        SET status = 'offline', last_error = @reason
        WHERE server_id = @serverId
        """;

    private const string SelectSamplesSql = """
        SELECT id, server_id, sampled_at, cpu_percent, memory_used_bytes,
               memory_total_bytes, load_1m, net_rx_bytes_sec, net_tx_bytes_sec, disks
        FROM server.server_metric_samples
        WHERE server_id = @serverId
        ORDER BY sampled_at DESC
        LIMIT @limit
        """;

    public async Task ReportAsync(
        Guid serverId,
        ServerAgentReport agent,
        ServerMetricReport metrics,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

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
                agent.HostInstance,
                agent.LastError,
                offlineSeconds = OfflineAfterSeconds,
            },
            transaction,
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition(
            InsertSampleSql,
            new
            {
                serverId,
                metrics.CpuPercent,
                metrics.MemoryUsedBytes,
                metrics.MemoryTotalBytes,
                metrics.Load1m,
                metrics.NetRxBytesSec,
                metrics.NetTxBytesSec,
                metrics.Disks,
            },
            transaction,
            cancellationToken: cancellationToken));

        await connection.ExecuteAsync(new CommandDefinition(
            DeleteExpiredSamplesSql,
            new { serverId, retention = SampleRetention },
            transaction,
            cancellationToken: cancellationToken));

        await transaction.CommitAsync(cancellationToken);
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

    public async Task<IReadOnlyList<ServerMetricRow>> GetRecentSamplesAsync(
        Guid serverId,
        int limit,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<ServerMetricRow>(new CommandDefinition(
            SelectSamplesSql,
            new { serverId, limit = Math.Clamp(limit, 1, 500) },
            cancellationToken: cancellationToken));

        return rows.ToList();
    }
}
