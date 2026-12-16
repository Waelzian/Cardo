using Cardo.ServerControl.Contracts;
using Dapper;
using Npgsql;

namespace Cardo.ServerControl.Stores;

/// <summary>10k 节点摄取所需的批量写入：单条 SQL 处理一批代理状态/样点。</summary>
public sealed partial class ServerAgentRuntimeStore
{
    private const int MaxRowsPerStatement = 5_000;

    private const string UpsertAgentsSql = """
        INSERT INTO server.server_agents (
            server_id, agent_version, os, arch, kernel, cpu_cores,
            memory_total_bytes, capabilities, files_roots, host_instance, connected_at,
            last_heartbeat_at, last_error, report_interval_seconds,
            docker_available, docker_version, docker_api_version, docker_os,
            capability_manifest, capability_observed_at)
        SELECT
            state.server_id, state.agent_version, state.os, state.arch, state.kernel, state.cpu_cores,
            state.memory_total_bytes, state.capabilities::jsonb, state.files_roots::jsonb,
            state.host_instance, now(),
            CASE WHEN state.touch_heartbeat OR existing.last_heartbeat_at IS NULL
                 THEN CASE WHEN state.touch_heartbeat THEN now() ELSE NULL END
                 ELSE existing.last_heartbeat_at END,
            state.last_error, state.report_interval_seconds,
            state.docker_available, state.docker_version, state.docker_api_version, state.docker_os,
            state.capability_manifest::jsonb, state.capability_observed_at
        FROM UNNEST(
            @serverIds::uuid[], @agentVersions::text[], @oses::text[], @arches::text[],
            @kernels::text[], @cpuCores::integer[], @memoryTotalBytes::bigint[],
            @capabilities::text[], @filesRoots::text[], @hostInstances::text[],
            @lastErrors::text[], @reportIntervals::integer[],
            @dockerAvailable::boolean[], @dockerVersions::text[],
            @dockerApiVersions::text[], @dockerOses::text[],
            @capabilityManifests::text[], @capabilityObservedAt::timestamptz[],
            @touchHeartbeats::boolean[]
        ) AS state(
            server_id, agent_version, os, arch, kernel, cpu_cores, memory_total_bytes,
            capabilities, files_roots, host_instance, last_error, report_interval_seconds,
            docker_available, docker_version, docker_api_version, docker_os,
            capability_manifest, capability_observed_at, touch_heartbeat)
        LEFT JOIN server.server_agents existing ON existing.server_id = state.server_id
        WHERE EXISTS (
            SELECT 1 FROM server.servers s
            WHERE s.id = state.server_id AND s.deleted_at IS NULL AND s.status = 'active')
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
            last_heartbeat_at = EXCLUDED.last_heartbeat_at,
            last_error = EXCLUDED.last_error,
            report_interval_seconds = EXCLUDED.report_interval_seconds,
            docker_available = EXCLUDED.docker_available,
            docker_version = EXCLUDED.docker_version,
            docker_api_version = EXCLUDED.docker_api_version,
            docker_os = EXCLUDED.docker_os,
            capability_manifest = COALESCE(EXCLUDED.capability_manifest, server.server_agents.capability_manifest),
            capability_observed_at = COALESCE(EXCLUDED.capability_observed_at, server.server_agents.capability_observed_at)
        """;

    private const string InsertSamplesBatchSql = """
        INSERT INTO server.server_metric_samples (
            server_id, sampled_at, cpu_percent, memory_used_bytes, memory_total_bytes,
            memory_available_bytes, swap_used_bytes, load_1m, load_5m, load_15m,
            net_rx_bytes_sec, net_tx_bytes_sec, disk_io_read_bytes, disk_io_write_bytes,
            networks, disks, uptime_seconds, process_count)
        SELECT
            sample.server_id, sample.sampled_at, sample.cpu_percent, sample.memory_used_bytes,
            sample.memory_total_bytes, sample.memory_available_bytes, sample.swap_used_bytes,
            sample.load_1m, sample.load_5m, sample.load_15m,
            sample.net_rx_bytes_sec, sample.net_tx_bytes_sec,
            sample.disk_io_read_bytes, sample.disk_io_write_bytes,
            sample.networks::jsonb, sample.disks::jsonb,
            sample.uptime_seconds, sample.process_count
        FROM UNNEST(
            @serverIds::uuid[], @sampledAt::timestamptz[], @cpuPercent::double precision[],
            @memoryUsedBytes::bigint[], @memoryTotalBytes::bigint[],
            @memoryAvailableBytes::bigint[], @swapUsedBytes::bigint[],
            @load1m::double precision[], @load5m::double precision[], @load15m::double precision[],
            @netRxBytesSec::double precision[], @netTxBytesSec::double precision[],
            @diskIoReadBytes::bigint[], @diskIoWriteBytes::bigint[],
            @networks::text[], @disks::text[],
            @uptimeSeconds::bigint[], @processCount::integer[]
        ) AS sample(
            server_id, sampled_at, cpu_percent, memory_used_bytes, memory_total_bytes,
            memory_available_bytes, swap_used_bytes, load_1m, load_5m, load_15m,
            net_rx_bytes_sec, net_tx_bytes_sec, disk_io_read_bytes, disk_io_write_bytes,
            networks, disks, uptime_seconds, process_count)
        WHERE EXISTS (
            SELECT 1 FROM server.servers s
            WHERE s.id = sample.server_id AND s.deleted_at IS NULL AND s.status = 'active')
        ON CONFLICT (server_id, sampled_at) DO NOTHING
        """;

    public async Task UpsertAgentsAsync(
        IReadOnlyDictionary<Guid, ServerAgentReport> agents,
        CancellationToken cancellationToken)
    {
        if (agents.Count == 0)
        {
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = agents.ToList();

        for (var offset = 0; offset < rows.Count; offset += MaxRowsPerStatement)
        {
            var chunk = rows.Skip(offset).Take(MaxRowsPerStatement).ToList();

            await connection.ExecuteAsync(new CommandDefinition(
                UpsertAgentsSql,
                new
                {
                    serverIds = chunk.Select(x => x.Key).ToArray(),
                    agentVersions = chunk.Select(x => x.Value.AgentVersion).ToArray(),
                    oses = chunk.Select(x => x.Value.Os).ToArray(),
                    arches = chunk.Select(x => x.Value.Arch).ToArray(),
                    kernels = chunk.Select(x => x.Value.Kernel).ToArray(),
                    cpuCores = chunk.Select(x => x.Value.CpuCores).ToArray(),
                    memoryTotalBytes = chunk.Select(x => x.Value.MemoryTotalBytes).ToArray(),
                    capabilities = chunk.Select(x => x.Value.Capabilities).ToArray(),
                    filesRoots = chunk.Select(x => x.Value.FilesRoots).ToArray(),
                    hostInstances = chunk.Select(x => x.Value.HostInstance).ToArray(),
                    lastErrors = chunk.Select(x => x.Value.LastError).ToArray(),
                    reportIntervals = chunk.Select(x => x.Value.ReportIntervalSeconds).ToArray(),
                    dockerAvailable = chunk.Select(x => x.Value.DockerAvailable).ToArray(),
                    dockerVersions = chunk.Select(x => x.Value.DockerVersion).ToArray(),
                    dockerApiVersions = chunk.Select(x => x.Value.DockerApiVersion).ToArray(),
                    dockerOses = chunk.Select(x => x.Value.DockerOs).ToArray(),
                    capabilityManifests = chunk.Select(x => x.Value.CapabilityManifest).ToArray(),
                    capabilityObservedAt = chunk.Select(x => x.Value.CapabilityObservedAt).ToArray(),
                    touchHeartbeats = chunk.Select(x => x.Value.TouchHeartbeat).ToArray(),
                    offlineSeconds = OfflineAfterSeconds,
                },
                cancellationToken: cancellationToken));
        }
    }

    public async Task InsertSamplesAsync(
        IReadOnlyList<(Guid ServerId, ServerMetricReport Sample)> samples,
        CancellationToken cancellationToken)
    {
        if (samples.Count == 0)
        {
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        for (var offset = 0; offset < samples.Count; offset += MaxRowsPerStatement)
        {
            var chunk = samples.Skip(offset).Take(MaxRowsPerStatement).ToList();

            await connection.ExecuteAsync(new CommandDefinition(
                InsertSamplesBatchSql,
                new
                {
                    serverIds = chunk.Select(x => x.ServerId).ToArray(),
                    sampledAt = chunk.Select(x => x.Sample.SampledAt).ToArray(),
                    cpuPercent = chunk.Select(x => x.Sample.CpuPercent).ToArray(),
                    memoryUsedBytes = chunk.Select(x => x.Sample.MemoryUsedBytes).ToArray(),
                    memoryTotalBytes = chunk.Select(x => x.Sample.MemoryTotalBytes).ToArray(),
                    memoryAvailableBytes = chunk.Select(x => x.Sample.MemoryAvailableBytes).ToArray(),
                    swapUsedBytes = chunk.Select(x => x.Sample.SwapUsedBytes).ToArray(),
                    load1m = chunk.Select(x => x.Sample.Load1m).ToArray(),
                    load5m = chunk.Select(x => x.Sample.Load5m).ToArray(),
                    load15m = chunk.Select(x => x.Sample.Load15m).ToArray(),
                    netRxBytesSec = chunk.Select(x => x.Sample.NetRxBytesSec).ToArray(),
                    netTxBytesSec = chunk.Select(x => x.Sample.NetTxBytesSec).ToArray(),
                    diskIoReadBytes = chunk.Select(x => x.Sample.DiskIoReadBytes).ToArray(),
                    diskIoWriteBytes = chunk.Select(x => x.Sample.DiskIoWriteBytes).ToArray(),
                    networks = chunk.Select(x => x.Sample.Networks).ToArray(),
                    disks = chunk.Select(x => x.Sample.Disks).ToArray(),
                    uptimeSeconds = chunk.Select(x => x.Sample.UptimeSeconds).ToArray(),
                    processCount = chunk.Select(x => x.Sample.ProcessCount).ToArray(),
                },
                cancellationToken: cancellationToken));
        }
    }
}
