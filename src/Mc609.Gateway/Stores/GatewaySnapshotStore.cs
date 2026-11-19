using Dapper;
using Npgsql;

namespace Mc609.Gateway.Stores;

public sealed record PublishedGatewaySnapshot(
    Guid Id,
    long Version,
    int SchemaVersion,
    string YarpVersion,
    string Payload,
    string Hash);

/// <summary>运行面只读入口：pointer + 快照，不读管理表。Dapper 独占读取。</summary>
public sealed class GatewaySnapshotStore(NpgsqlDataSource dataSource)
{
    public async Task<PublishedGatewaySnapshot?> ReadPublishedAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT s.id AS "Id",
                   s.version AS "Version",
                   s.schema_version AS "SchemaVersion",
                   s.yarp_version AS "YarpVersion",
                   s.payload::text AS "Payload",
                   s.hash AS "Hash"
            FROM gateway.published_pointer p
            JOIN gateway.config_snapshots s ON s.id = p.snapshot_id
            WHERE p.id = 1
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<PublishedGatewaySnapshot>(
            new CommandDefinition(sql, cancellationToken: cancellationToken));
    }
}
