using Dapper;
using Npgsql;

namespace Mc609.Gateway.Stores;

/// <summary>pointer 版本轮询。只读单行，不加载快照载荷。</summary>
public sealed class GatewayPublishedPointerStore(NpgsqlDataSource dataSource)
{
    public async Task<long> ReadVersionAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT version
            FROM gateway.published_pointer
            WHERE id = 1
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<long?>(
                   new CommandDefinition(sql, cancellationToken: cancellationToken))
               ?? 0;
    }
}
