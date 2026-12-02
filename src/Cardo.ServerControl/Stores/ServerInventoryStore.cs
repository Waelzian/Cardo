using Dapper;
using Npgsql;

namespace Cardo.ServerControl.Stores;

public sealed record ServerInventorySnapshotRow(
    Guid ServerId,
    DateTime CollectedAt,
    string Services,
    string Containers,
    string? Error,
    DateTime UpdatedAt);

/// <summary>
/// 服务/容器最新快照（<c>server.server_inventory_snapshots</c>）。
/// 该表由 Dapper 独占，<see cref="Cardo.Data.CardoDbContext"/> 不映射。
/// </summary>
public sealed class ServerInventoryStore(NpgsqlDataSource dataSource)
{
    private const string UpsertSql = """
        INSERT INTO server.server_inventory_snapshots (
            server_id, collected_at, services, containers, error, updated_at)
        VALUES (
            @serverId, @collectedAt, @services::jsonb, @containers::jsonb, @error, now())
        ON CONFLICT (server_id) DO UPDATE SET
            collected_at = EXCLUDED.collected_at,
            services = EXCLUDED.services,
            containers = EXCLUDED.containers,
            error = EXCLUDED.error,
            updated_at = now()
        """;

    private const string SelectSql = """
        SELECT server_id, collected_at, services, containers, error, updated_at
        FROM server.server_inventory_snapshots
        WHERE server_id = @serverId
        """;

    public async Task UpsertAsync(
        Guid serverId,
        DateTimeOffset collectedAt,
        string servicesJson,
        string containersJson,
        string? error,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            UpsertSql,
            new { serverId, collectedAt, services = servicesJson, containers = containersJson, error },
            cancellationToken: cancellationToken));
    }

    public async Task<ServerInventorySnapshotRow?> GetAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<ServerInventorySnapshotRow>(new CommandDefinition(
            SelectSql,
            new { serverId },
            cancellationToken: cancellationToken));
    }
}
