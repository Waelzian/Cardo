using Dapper;
using Npgsql;

namespace Cardo.GatewayControl.Stores;

/// <summary>
/// 部署单写者租约（gateway.cluster_leases）。写入方是 Dapper：
/// 抢锁、续约与释放都是单条条件 SQL，不做“先查再改”。
/// </summary>
public sealed class ClusterLeaseStore(NpgsqlDataSource dataSource)
{
    public static readonly TimeSpan LeaseTtl = TimeSpan.FromSeconds(90);

    private const string AcquireSql = """
        INSERT INTO gateway.cluster_leases (deployment_id, owner, expires_at, acquired_at)
        VALUES (@deploymentId, @owner, now() + @ttl, now())
        ON CONFLICT (deployment_id) DO UPDATE
        SET owner = EXCLUDED.owner,
            expires_at = EXCLUDED.expires_at,
            acquired_at = now()
        WHERE gateway.cluster_leases.expires_at < now()
        RETURNING deployment_id
        """;

    private const string RenewSql = """
        UPDATE gateway.cluster_leases
        SET expires_at = now() + @ttl
        WHERE deployment_id = @deploymentId AND owner = @owner
        RETURNING deployment_id
        """;

    private const string ReleaseSql = """
        DELETE FROM gateway.cluster_leases
        WHERE deployment_id = @deploymentId AND owner = @owner
        """;

    private const string HeldSql = """
        SELECT EXISTS (
            SELECT 1 FROM gateway.cluster_leases
            WHERE deployment_id = @deploymentId AND expires_at > now()
        )
        """;

    public async Task<bool> TryAcquireAsync(
        Guid deploymentId,
        string owner,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var acquired = await Dapper.SqlMapper.QuerySingleOrDefaultAsync<Guid?>(
            connection,
            AcquireSql,
            new { deploymentId, owner, ttl = LeaseTtl });

        return acquired is not null;
    }

    public async Task<bool> RenewAsync(
        Guid deploymentId,
        string owner,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var renewed = await Dapper.SqlMapper.QuerySingleOrDefaultAsync<Guid?>(
            connection,
            RenewSql,
            new { deploymentId, owner, ttl = LeaseTtl });

        return renewed is not null;
    }

    public async Task ReleaseAsync(
        Guid deploymentId,
        string owner,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            ReleaseSql,
            new { deploymentId, owner });
    }

    public async Task<bool> IsHeldAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await Dapper.SqlMapper.QuerySingleAsync<bool>(
            connection,
            HeldSql,
            new { deploymentId });
    }
}
