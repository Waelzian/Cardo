using Dapper;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>
/// 运行面令牌撤销。所有写操作都是幂等的批量 UPDATE；
/// 需要与 EF 写入同事务时传入同一个 NpgsqlTransaction。
/// 被撤销的业务 access token 同步删除 Redis 映射并写墓碑。
/// </summary>
public sealed class TokenRevocationStore(
    NpgsqlDataSource dataSource,
    IInternalTokenCache internalTokenCache,
    ITokenMappingStore mappings,
    IRevocationSet revocationSet,
    ILogger<TokenRevocationStore> logger)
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

    // 按 family_id 撤族：先撤 access，再撤 refresh。两个语句在同一事务内执行。
    private const string RevokeFamilyAccess = """
        UPDATE identity.access_tokens a
        SET revoked_at = now()
        WHERE a.revoked_at IS NULL
          AND a.family_id IN (
              SELECT t.family_id
              FROM identity.refresh_tokens t
              WHERE {0} AND t.family_id IS NOT NULL
          )
        """;

    private const string RevokeFamilyRefresh = """
        UPDATE identity.refresh_tokens rt
        SET revoked_at = now()
        WHERE rt.revoked_at IS NULL
          AND rt.family_id IN (
              SELECT t.family_id
              FROM identity.refresh_tokens t
              WHERE {0} AND t.family_id IS NOT NULL
          )
        """;

    public async Task RevokeByClientAsync(
        string clientId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeAllAsync("client_id = @clientId", new { clientId }, cancellationToken, transaction);
        await internalTokenCache.RemoveByClientAsync(clientId, cancellationToken);
    }

    public async Task RevokeByUserAsync(
        Guid userId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeAllAsync("user_id = @userId", new { userId }, cancellationToken, transaction);
        await internalTokenCache.RemoveByUserAsync(userId, cancellationToken);
    }

    public async Task RevokeBySessionAsync(
        Guid sid,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeAllAsync("sid = @sid", new { sid }, cancellationToken, transaction);
        await internalTokenCache.RemoveBySessionAsync(sid, cancellationToken);
        revocationSet.MarkSessionRevoked(sid);
    }

    /// <summary>
    /// 交互重认证轮换旧会话时使用。保留旧 sid 下的交互授权请求，
    /// 因为触发重认证的那个 request_id 还要在登录完成后继续使用。
    /// </summary>
    public async Task RevokeBySessionForRotationAsync(
        Guid sid,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await ExecuteAsync(
            [RevokeAccess, RevokeRefresh, ExpireCodes, ExpireDeviceCodes],
            "sid = @sid",
            new { sid },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveBySessionAsync(sid, cancellationToken);
        revocationSet.MarkSessionRevoked(sid);
    }

    public async Task RevokeByFamilyAsync(
        Guid familyId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await ExecuteAsync(
            [RevokeAccess, RevokeRefresh],
            "family_id = @familyId",
            new { familyId },
            cancellationToken,
            transaction);

        // 同一族的 access token 共享 sid；按会话索引失效内部 JWT 缓存。
        var sid = await QueryScalarAsync<Guid?>(
            "SELECT sid FROM identity.refresh_tokens WHERE family_id = @familyId AND sid IS NOT NULL LIMIT 1",
            new { familyId },
            cancellationToken,
            transaction);
        if (sid is { } session)
        {
            await internalTokenCache.RemoveBySessionAsync(session, cancellationToken);
        }
    }

    /// <summary>撤销客户端下全部 refresh 族（含其 access token）。用于关闭离线访问等整客户端缩权。</summary>
    public async Task RevokeFamiliesByClientAsync(
        string clientId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeFamiliesAsync(
            "t.client_id = @clientId",
            new { clientId },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveByClientAsync(clientId, cancellationToken);
    }

    /// <summary>撤销客户端下绑定了指定资源的 refresh 族。</summary>
    public async Task RevokeFamiliesByClientResourceAsync(
        string clientId,
        string resourceIdentifier,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeFamiliesAsync(
            "t.client_id = @clientId AND t.resource_identifier = @resourceIdentifier",
            new { clientId, resourceIdentifier },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveByClientAsync(clientId, cancellationToken);
    }

    /// <summary>撤销客户端下 scope 中包含指定值的 refresh 族。</summary>
    public async Task RevokeFamiliesByClientScopeAsync(
        string clientId,
        string scopeName,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeFamiliesAsync(
            "t.client_id = @clientId AND @scopeName = ANY(string_to_array(t.scope, ' '))",
            new { clientId, scopeName },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveByClientAsync(clientId, cancellationToken);
    }

    /// <summary>资源停用或删除时，撤销所有客户端绑定该资源的 refresh 族。</summary>
    public async Task RevokeFamiliesByResourceAsync(
        string resourceIdentifier,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeFamiliesAsync(
            "t.resource_identifier = @resourceIdentifier",
            new { resourceIdentifier },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveByResourceAsync(resourceIdentifier, cancellationToken);
    }

    /// <summary>Scope 删除时，撤销所有携带该 scope 的 refresh 族。</summary>
    public async Task RevokeFamiliesByScopeAsync(
        string scopeName,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeFamiliesAsync(
            "@scopeName = ANY(string_to_array(t.scope, ' '))",
            new { scopeName },
            cancellationToken,
            transaction);

        // 携带该 scope 的 access token 属于各会话；按会话索引批量失效内部 JWT 缓存。
        var sids = await QueryListAsync<Guid>(
            """
            SELECT DISTINCT sid
            FROM identity.refresh_tokens
            WHERE @scopeName = ANY(string_to_array(scope, ' ')) AND sid IS NOT NULL
            """,
            new { scopeName },
            cancellationToken,
            transaction);

        foreach (var sid in sids)
        {
            await internalTokenCache.RemoveBySessionAsync(sid, cancellationToken);
        }
    }

    private Task RevokeFamiliesAsync(
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
        => ExecuteAsync(
            [RevokeFamilyAccess, RevokeFamilyRefresh],
            predicate,
            parameters,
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

    /// <summary>
    /// 用户撤销某个资源的离线访问时，只撤销该资源的 refresh token；
    /// resourceIdentifier 为空表示平台级离线同意（refresh_token.resource_identifier IS NULL）。
    /// </summary>
    public Task RevokeRefreshByUserClientResourceAsync(
        Guid userId,
        string clientId,
        string? resourceIdentifier,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => ExecuteAsync(
            [RevokeRefresh],
            resourceIdentifier is null
                ? "user_id = @userId AND client_id = @clientId AND resource_identifier IS NULL"
                : "user_id = @userId AND client_id = @clientId AND resource_identifier = @resourceIdentifier",
            new { userId, clientId, resourceIdentifier },
            cancellationToken,
            transaction);

    /// <summary>用户撤销某个客户端的授权时，撤销该客户端下全部令牌与未完成的授权流程。</summary>
    public async Task RevokeByUserClientAsync(
        Guid userId,
        string clientId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeAllAsync(
            "user_id = @userId AND client_id = @clientId",
            new { userId, clientId },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveByUserAsync(userId, cancellationToken);
        await internalTokenCache.RemoveByClientAsync(clientId, cancellationToken);
    }

    public async Task RevokeAccessTokenAsync(
        string tokenHash,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await ExecuteAsync(
            [RevokeAccess],
            "token_hash = @tokenHash",
            new { tokenHash },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveAsync(tokenHash, cancellationToken);
    }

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

    private async Task<T?> QueryScalarAsync<T>(
        string sql,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
    {
        if (transaction is not null)
        {
            return await transaction.Connection!.QuerySingleOrDefaultAsync<T>(new CommandDefinition(
                sql,
                parameters,
                transaction,
                cancellationToken: cancellationToken));
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<T>(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken));
    }

    private async Task<List<T>> QueryListAsync<T>(
        string sql,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
    {
        if (transaction is not null)
        {
            return (await transaction.Connection!.QueryAsync<T>(new CommandDefinition(
                sql,
                parameters,
                transaction,
                cancellationToken: cancellationToken))).ToList();
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return (await connection.QueryAsync<T>(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken))).ToList();
    }

    private async Task ExecuteAsync(
        IReadOnlyList<string> templates,
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
    {
        var revoked = new List<RevokedAccessToken>();

        if (transaction is not null)
        {
            foreach (var template in templates)
            {
                if (IsAccessTokenTemplate(template))
                {
                    revoked.AddRange(await QueryRevokedAsync(
                        template,
                        predicate,
                        parameters,
                        cancellationToken,
                        transaction));
                    continue;
                }

                await transaction.Connection!.ExecuteAsync(new CommandDefinition(
                    string.Format(template, predicate),
                    parameters,
                    transaction,
                    cancellationToken: cancellationToken));
            }

            // 事务调用方可能稍后回滚；墓碑按 fail-closed 处理，宁可拒绝也不让撤销令牌复活。
            await TombstoneAsync(revoked, cancellationToken);
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var dbTransaction = await connection.BeginTransactionAsync(cancellationToken);

        foreach (var template in templates)
        {
            if (IsAccessTokenTemplate(template))
            {
                revoked.AddRange(await QueryRevokedAsync(
                    template,
                    predicate,
                    parameters,
                    cancellationToken,
                    dbTransaction));
                continue;
            }

            await connection.ExecuteAsync(new CommandDefinition(
                string.Format(template, predicate),
                parameters,
                dbTransaction,
                cancellationToken: cancellationToken));
        }

        await dbTransaction.CommitAsync(cancellationToken);
        await TombstoneAsync(revoked, cancellationToken);
    }

    private static bool IsAccessTokenTemplate(string template)
        => template.Contains("identity.access_tokens", StringComparison.Ordinal);

    private static async Task<List<RevokedAccessToken>> QueryRevokedAsync(
        string template,
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction transaction)
    {
        var sql = string.Format(template, predicate) + """

            RETURNING token_hash AS "TokenHash",
                      expires_at AS "ExpiresAt",
                      resource_identifier AS "ResourceIdentifier"
            """;

        var rows = await transaction.Connection!.QueryAsync<RevokedAccessToken>(new CommandDefinition(
            sql,
            parameters,
            transaction,
            cancellationToken: cancellationToken));

        return rows
            .Where(x => x.ResourceIdentifier.StartsWith(
                CardoResourceIdentifiers.Prefix,
                StringComparison.Ordinal))
            .ToList();
    }

    private async Task TombstoneAsync(
        IReadOnlyList<RevokedAccessToken> revoked,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var row in revoked)
        {
            if (row.ExpiresAt <= now)
            {
                continue;
            }

            try
            {
                await mappings.TombstoneAsync(row.TokenHash, row.ExpiresAt, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    ex,
                    "撤销墓碑写入失败；resolve 仍会按数据库撤销状态拒绝令牌。token={TokenHint}。",
                    row.TokenHash.Length <= 8 ? row.TokenHash : row.TokenHash[..8]);
            }
        }
    }

    private sealed class RevokedAccessToken
    {
        public string TokenHash { get; set; } = string.Empty;

        public DateTimeOffset ExpiresAt { get; set; }

        public string ResourceIdentifier { get; set; } = string.Empty;
    }
}
