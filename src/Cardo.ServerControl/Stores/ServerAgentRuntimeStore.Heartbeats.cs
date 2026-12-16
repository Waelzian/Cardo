using Dapper;
using Npgsql;

namespace Cardo.ServerControl.Stores;

/// <summary>会话心跳只推进在线时间戳，不覆盖遥测状态字段。</summary>
public sealed partial class ServerAgentRuntimeStore
{
    private const string UpsertHeartbeatsSql = """
        INSERT INTO server.server_agents (
            server_id, connected_at, last_heartbeat_at, report_interval_seconds)
        SELECT
            beat.server_id, beat.heartbeat_at, beat.heartbeat_at, 10
        FROM UNNEST(@serverIds::uuid[], @heartbeats::timestamptz[]) AS beat(server_id, heartbeat_at)
        WHERE EXISTS (
            SELECT 1 FROM server.servers s
            WHERE s.id = beat.server_id AND s.deleted_at IS NULL AND s.status = 'active')
        ON CONFLICT (server_id) DO UPDATE SET
            last_heartbeat_at = EXCLUDED.last_heartbeat_at,
            connected_at = CASE
                WHEN server.server_agents.last_heartbeat_at IS NULL
                     OR server.server_agents.last_heartbeat_at < now() - make_interval(secs =>
                         GREATEST(@offlineSeconds, COALESCE(server.server_agents.report_interval_seconds, 10) * 3)::double precision)
                    THEN EXCLUDED.connected_at
                ELSE server.server_agents.connected_at
            END
        """;

    public async Task UpsertHeartbeatsAsync(
        IReadOnlyDictionary<Guid, DateTime> heartbeats,
        CancellationToken cancellationToken)
    {
        if (heartbeats.Count == 0)
        {
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = heartbeats.ToList();

        for (var offset = 0; offset < rows.Count; offset += MaxRowsPerStatement)
        {
            var chunk = rows.Skip(offset).Take(MaxRowsPerStatement).ToList();

            await connection.ExecuteAsync(new CommandDefinition(
                UpsertHeartbeatsSql,
                new
                {
                    serverIds = chunk.Select(x => x.Key).ToArray(),
                    heartbeats = chunk.Select(x => x.Value).ToArray(),
                    offlineSeconds = OfflineAfterSeconds,
                },
                cancellationToken: cancellationToken));
        }
    }
}
