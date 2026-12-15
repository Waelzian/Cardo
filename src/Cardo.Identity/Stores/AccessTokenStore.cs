using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>opaque access token 存储。查询按哈希命中，并检查关联会话未被显式撤销。</summary>
public sealed partial class AccessTokenStore(NpgsqlDataSource dataSource)
{
    private const string SelectColumns = """
        t.id, t.token_hash, t.client_id, t.user_id, t.sid, t.resource_identifier,
        t.scope, t.source, t.family_id, t.authorization_code_id, t.parent_token_id,
        t.auth_time, t.created_at, t.expires_at, t.revoked_at
        """;

    public Task CreateAsync(AccessTokenRecord record, CancellationToken cancellationToken)
        => ExecuteCreateAsync(record, null, cancellationToken);

    /// <summary>在令牌签发事务内写入；与消费、族撤销共享同一个连接和事务。</summary>
    public Task CreateAsync(
        AccessTokenRecord record,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
        => ExecuteCreateAsync(record, transaction, cancellationToken);

    private async Task ExecuteCreateAsync(
        AccessTokenRecord record,
        NpgsqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO identity.access_tokens
                (id, token_hash, client_id, user_id, sid, resource_identifier, scope,
                 source, family_id, authorization_code_id, parent_token_id, auth_time,
                 created_at, expires_at)
            VALUES
                (@Id, @TokenHash, @ClientId, @UserId, @Sid, @ResourceIdentifier, @Scope,
                 @Source, @FamilyId, @AuthorizationCodeId, @ParentTokenId, @AuthTime,
                 @CreatedAt, @ExpiresAt)
            ON CONFLICT (id) DO NOTHING
            """;

        var connection = transaction?.Connection;
        if (transaction is not null && connection is null)
        {
            throw new InvalidOperationException("令牌事务没有关联连接。");
        }

        var owned = connection is null;
        connection ??= await dataSource.OpenConnectionAsync(cancellationToken);

        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                sql,
                record,
                transaction,
                cancellationToken: cancellationToken));
        }
        finally
        {
            if (owned)
            {
                await connection.DisposeAsync();
            }
        }
    }

    public async Task<AccessTokenRecord?> FindAsync(
        string tokenHash,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.access_tokens t
            WHERE t.token_hash = @tokenHash
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { tokenHash },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    /// <summary>
    /// 有效令牌：未过期、未撤销，且关联会话未被显式撤销。
    /// 不要求会话 expires_at > now()，access token 的自身有效期才是边界。
    /// </summary>
    public async Task<AccessTokenRecord?> FindActiveAsync(
        string tokenHash,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.access_tokens t
            LEFT JOIN identity.sessions s ON s.sid = t.sid
            WHERE t.token_hash = @tokenHash
              AND t.revoked_at IS NULL
              AND t.expires_at > now()
              AND (t.sid IS NULL OR (s.sid IS NOT NULL AND s.revoked_at IS NULL))
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { tokenHash },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    /// <summary>
    /// 网关兑换：一次只读查询同时校验令牌、会话、客户端、用户与目标资源。
    /// 客户端凭据令牌没有 user_id，跳过用户检查与会话检查。
    /// 会话必须存活且未过绝对寿命；当前持有 platform.admin 的用户会话
    /// 另受 created_at + 管理员绝对寿命 约束（与控制台判定一致）。
    /// </summary>
    public async Task<AccessTokenRecord?> FindActiveForGatewayAsync(
        string tokenHash,
        TimeSpan adminLifetime,
        string adminPermission,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.access_tokens t
            JOIN oidc.clients c ON c.client_id = t.client_id
            LEFT JOIN identity.sessions s ON s.sid = t.sid
            LEFT JOIN identity.users u ON u.id = t.user_id
            JOIN oidc.resources r ON r.identifier = t.resource_identifier
            WHERE t.token_hash = @tokenHash
              AND t.revoked_at IS NULL
              AND t.expires_at > now()
              AND c.enabled = true
              AND r.enabled = true
              AND (t.sid IS NULL OR (
                      s.sid IS NOT NULL
                      AND s.revoked_at IS NULL
                      AND s.expires_at > now()
                      AND s.absolute_expires_at > now()
                      AND (
                          s.created_at + @adminLifetime > now()
                          OR NOT EXISTS (
                              SELECT 1
                              FROM identity.role_assignments ra
                              JOIN identity.role_permissions rp ON rp.role_id = ra.role_id
                              WHERE rp.permission = @adminPermission
                                AND (ra.user_id = t.user_id
                                     OR (ra.group_id IS NOT NULL AND EXISTS (
                                         SELECT 1 FROM identity.group_members gm
                                         WHERE gm.group_id = ra.group_id AND gm.user_id = t.user_id)))
                          )
                      )
                  ))
              AND (t.user_id IS NULL OR (u.id IS NOT NULL AND u.status = 'active'))
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { tokenHash, adminLifetime, adminPermission },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    public async Task<int> PurgeExpiredAsync(DateTimeOffset olderThan, CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM identity.access_tokens
            WHERE expires_at < @olderThan
               OR (revoked_at IS NOT NULL AND revoked_at < @olderThan)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { olderThan },
            cancellationToken: cancellationToken));
    }

    internal sealed class Row
    {
        public Guid Id { get; set; }
        public string TokenHash { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public Guid? UserId { get; set; }
        public Guid? Sid { get; set; }
        public string ResourceIdentifier { get; set; } = string.Empty;
        public string Scope { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public Guid? FamilyId { get; set; }
        public Guid? AuthorizationCodeId { get; set; }
        public Guid? ParentTokenId { get; set; }
        public DateTimeOffset? AuthTime { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? RevokedAt { get; set; }

        public AccessTokenRecord ToRecord()
            => new(
                Id,
                TokenHash,
                ClientId,
                UserId,
                Sid,
                ResourceIdentifier,
                Scope,
                Source,
                FamilyId,
                AuthorizationCodeId,
                ParentTokenId,
                AuthTime,
                CreatedAt,
                ExpiresAt,
                RevokedAt);
    }
}
