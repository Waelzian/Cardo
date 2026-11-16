using Dapper;
using Npgsql;

namespace Mc609.IdP.Stores;

/// <summary>
/// 运行面令牌撤销。所有写操作都是幂等的批量 UPDATE；
/// 需要与 EF 写入同事务时传入同一个 NpgsqlTransaction。
/// </summary>
public sealed class TokenRevocationStore(NpgsqlDataSource dataSource)
{
    private const string RevokeAccess = """
        UPDATE identity.access_tokens
        SET revoked_at = now()
        WHERE {0} AND revoked_at IS NULL
        """;

    private const string RevokeRefresh = """
        UPDATE identity.refresh_tokens
        SET revoked_at = now()
        WHERE {0} AND revoked_at IS NULL
        """;

    private const string ExpireCodes = """
        UPDATE identity.authorization_codes
        SET used_at = now()
        WHERE {0} AND used_at IS NULL
        """;

    private const string ExpireRequests = """
        UPDATE identity.authorization_requests
        SET status = 'expired'
        WHERE {0} AND status NOT IN ('consumed', 'expired')
        """;

    private const string ExpireDeviceCodes = """
        UPDATE identity.device_codes
        SET status = 'expired'
        WHERE {0} AND status IN ('pending', 'approved')
        """;

    public Task RevokeByClientAsync(
        string clientId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => RevokeAllAsync("client_id = @clientId", new { clientId }, cancellationToken, transaction);

    public Task RevokeByUserAsync(
        Guid userId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => RevokeAllAsync("user_id = @userId", new { userId }, cancellationToken, transaction);

    public Task RevokeBySessionAsync(
        Guid sid,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => RevokeAllAsync("sid = @sid", new { sid }, cancellationToken, transaction);

    /// <summary>
    /// 交互重认证轮换旧会话时使用。保留旧 sid 下的交互授权请求，
    /// 因为触发重认证的那个 request_id 还要在登录完成后继续使用。
    /// </summary>
    public Task RevokeBySessionForRotationAsync(
        Guid sid,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => ExecuteAsync(
            [RevokeAccess, RevokeRefresh, ExpireCodes, ExpireDeviceCodes],
            "sid = @sid",
            new { sid },
            cancellationToken,
            transaction);

    public Task RevokeByFamilyAsync(
        Guid familyId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => ExecuteAsync(
            [RevokeAccess, RevokeRefresh],
            "family_id = @familyId",
            new { familyId },
            cancellationToken,
            transaction);

    /// <summary>用户拒绝离线访问时，撤销该客户端下的 refresh token。</summary>
    public Task RevokeRefreshByUserClientAsync(
        Guid userId,
        string clientId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => ExecuteAsync(
            [RevokeRefresh],
            "user_id = @userId AND client_id = @clientId",
            new { userId, clientId },
            cancellationToken,
            transaction);

    /// <summary>用户撤销某个客户端的授权时，撤销该客户端下全部令牌与未完成的授权流程。</summary>
    public Task RevokeByUserClientAsync(
        Guid userId,
        string clientId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => RevokeAllAsync(
            "user_id = @userId AND client_id = @clientId",
            new { userId, clientId },
            cancellationToken,
            transaction);

    public Task RevokeAccessTokenAsync(
        string tokenHash,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => ExecuteAsync(
            [RevokeAccess],
            "token_hash = @tokenHash",
            new { tokenHash },
            cancellationToken,
            transaction);

    private Task RevokeAllAsync(
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
        => ExecuteAsync(
            [RevokeAccess, RevokeRefresh, ExpireCodes, ExpireRequests, ExpireDeviceCodes],
            predicate,
            parameters,
            cancellationToken,
            transaction);

    private async Task ExecuteAsync(
        IReadOnlyList<string> templates,
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
    {
        if (transaction is not null)
        {
            foreach (var template in templates)
            {
                await transaction.Connection!.ExecuteAsync(new CommandDefinition(
                    string.Format(template, predicate),
                    parameters,
                    transaction,
                    cancellationToken: cancellationToken));
            }

            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var dbTransaction = await connection.BeginTransactionAsync(cancellationToken);

        foreach (var template in templates)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                string.Format(template, predicate),
                parameters,
                dbTransaction,
                cancellationToken: cancellationToken));
        }

        await dbTransaction.CommitAsync(cancellationToken);
    }
}
