using Dapper;
using Npgsql;

namespace Cardo.Observability.Alerts;

/// <summary>Agent 在线状态由心跳新鲜度派生；该表由 ServerControl 的 Dapper 独占写入，这里只读。</summary>
public sealed class AgentOfflineReader(NpgsqlDataSource dataSource)
{
    private const string Sql = """
        SELECT s.id AS ServerId, s.name AS Name, a.last_heartbeat_at AS LastHeartbeatAt
        FROM server.servers s
        JOIN server.server_agents a ON a.server_id = s.id
        WHERE s.deleted_at IS NULL
          AND s.status = 'active'
          AND a.last_heartbeat_at < now() - make_interval(
                secs => GREATEST(@offlineSeconds, a.report_interval_seconds * 3)::double precision)
        """;

    public async Task<IReadOnlyList<OfflineAgent>> ListAsync(
        int offlineSeconds,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<OfflineAgent>(new CommandDefinition(
            Sql,
            new { offlineSeconds },
            cancellationToken: cancellationToken));

        return rows.ToList();
    }
}

public sealed class OfflineAgent
{
    public Guid ServerId { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTime LastHeartbeatAt { get; set; }
}
