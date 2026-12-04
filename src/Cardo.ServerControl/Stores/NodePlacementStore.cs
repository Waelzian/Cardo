using Cardo.ServerControl.Contracts;
using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.ServerControl.Stores;

/// <summary>
/// 节点放置读模型。server.servers 归 EF、server.server_agents 归 Dapper；
/// 这里只做只读 join，不写任何表。
/// </summary>
public sealed class NodePlacementStore(
    NpgsqlDataSource dataSource,
    IOptions<ServerOptions> options)
{
    private int OfflineAfterSeconds => Math.Clamp(options.Value.OfflineAfterSeconds, 5, 3600);

    private const string SelectSql = """
        SELECT
            s.id AS id,
            s.name AS name,
            s.environment_id AS environment_id,
            e.name AS environment_name,
            COALESCE(a.last_heartbeat_at > now() - make_interval(secs => GREATEST(@offlineSeconds, COALESCE(a.report_interval_seconds, 5) * 3)::double precision), false) AS online,
            s.maintenance_mode AS maintenance_mode,
            a.os AS os,
            a.arch AS arch,
            COALESCE(a.cpu_cores, 0) AS cpu_cores,
            COALESCE(a.memory_total_bytes, 0) AS memory_bytes,
            COALESCE(a.docker_available, false) AS docker_available,
            a.docker_version AS docker_version,
            a.docker_api_version AS docker_api_version,
            COALESCE(s.tags, '[]'::jsonb)::text AS tags,
            COALESCE(a.capabilities::text, '[]') AS capabilities
        FROM server.servers s
        LEFT JOIN server.server_agents a ON a.server_id = s.id
        LEFT JOIN control.environments e ON e.id = s.environment_id
        WHERE s.deleted_at IS NULL
          AND s.status = 'active'
          AND (@environmentId::uuid IS NULL OR s.environment_id = @environmentId::uuid)
          AND (@tags::jsonb = '[]'::jsonb OR s.tags @> @tags::jsonb)
        ORDER BY e.sort_order NULLS FIRST, s.name
        """;

    private const string SelectOneSql = """
        SELECT
            s.id AS id,
            s.name AS name,
            s.environment_id AS environment_id,
            e.name AS environment_name,
            COALESCE(a.last_heartbeat_at > now() - make_interval(secs => GREATEST(@offlineSeconds, COALESCE(a.report_interval_seconds, 5) * 3)::double precision), false) AS online,
            s.maintenance_mode AS maintenance_mode,
            a.os AS os,
            a.arch AS arch,
            COALESCE(a.cpu_cores, 0) AS cpu_cores,
            COALESCE(a.memory_total_bytes, 0) AS memory_bytes,
            COALESCE(a.docker_available, false) AS docker_available,
            a.docker_version AS docker_version,
            a.docker_api_version AS docker_api_version,
            COALESCE(s.tags, '[]'::jsonb)::text AS tags,
            COALESCE(a.capabilities::text, '[]') AS capabilities
        FROM server.servers s
        LEFT JOIN server.server_agents a ON a.server_id = s.id
        LEFT JOIN control.environments e ON e.id = s.environment_id
        WHERE s.deleted_at IS NULL AND s.id = @nodeId
        """;

    public async Task<IReadOnlyList<AppNodePlacement>> ListAsync(
        IReadOnlyList<string> tags,
        Guid? environmentId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<AppNodePlacement>(new CommandDefinition(
            SelectSql,
            new
            {
                tags = System.Text.Json.JsonSerializer.Serialize(tags),
                environmentId,
                offlineSeconds = OfflineAfterSeconds,
            },
            cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<AppNodePlacement?> GetAsync(Guid nodeId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QueryFirstOrDefaultAsync<AppNodePlacement>(new CommandDefinition(
            SelectOneSql,
            new { nodeId, offlineSeconds = OfflineAfterSeconds },
            cancellationToken: cancellationToken));
    }
}
