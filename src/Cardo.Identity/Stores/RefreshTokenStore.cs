using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>refresh token 存储。轮换用条件 UPDATE 抢占旧令牌，插入新令牌在同一事务内完成。</summary>
public sealed class RefreshTokenStore(NpgsqlDataSource dataSource)
{
    private const string SelectColumns = """
        id, token_hash, family_id, client_id, user_id, sid, resource_identifier,
        scope, nonce, auth_time, amr::text AS amr_json, created_at, expires_at,
        used_at, rotated_to, revoked_at, reuse_detected_at
        """;

    public Task CreateAsync(RefreshTokenRecord record, CancellationToken cancellationToken)
        => ExecuteCreateAsync(record, null, cancellationToken);

    /// <summary>在令牌签发事务内写入；与消费、族撤销共享同一个连接和事务。</summary>
    public Task CreateAsync(
        RefreshTokenRecord record,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
        => ExecuteCreateAsync(record, transaction, cancellationToken);

    private async Task ExecuteCreateAsync(
        RefreshTokenRecord record,
        NpgsqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO identity.refresh_tokens
                (id, token_hash, family_id, client_id, user_id, sid, resource_identifier,
                 scope, nonce, auth_time, amr, created_at, expires_at)
            VALUES
                (@Id, @TokenHash, @FamilyId, @ClientId, @UserId, @Sid, @ResourceIdentifier,
                 @Scope, @Nonce, @AuthTime, CAST(@Amr AS jsonb), @CreatedAt, @ExpiresAt)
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
                ToParameters(record),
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

    public async Task<RefreshTokenRecord?> FindAsync(
        string tokenHash,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.refresh_tokens
            WHERE token_hash = @tokenHash
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { tokenHash },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    /// <summary>
    /// 可用于轮换的 refresh token：未过期、未撤销、未使用，且关联会话未被显式撤销。
    /// 不要求会话 expires_at > now()，离线访问依赖这个语义。
    /// </summary>
    public async Task<RefreshTokenRecord?> FindActiveAsync(
        string tokenHash,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.refresh_tokens t
            LEFT JOIN identity.sessions s ON s.sid = t.sid
            WHERE t.token_hash = @tokenHash
              AND t.revoked_at IS NULL
              AND t.used_at IS NULL
              AND t.expires_at > now()
              AND (s.sid IS NOT NULL AND s.revoked_at IS NULL)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { tokenHash },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    /// <summary>
    /// 原子轮换：旧 token 标记 used，插入新 token。必须在令牌签发事务内执行；
    /// 轮换失败时返回实际的 used_at，供调用方执行 10 秒宽限判定。
    /// </summary>
    public async Task<RefreshTokenRotation> RotateAsync(
        string oldTokenHash,
        RefreshTokenRecord newRecord,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var connection = transaction.Connection
                         ?? throw new InvalidOperationException("令牌事务没有关联连接。");

        const string update = """
            UPDATE identity.refresh_tokens
            SET used_at = now(), rotated_to = @newId
            WHERE token_hash = @oldTokenHash
              AND used_at IS NULL
              AND revoked_at IS NULL
              AND expires_at > now()
            RETURNING id
            """;

        var updated = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            update,
            new { oldTokenHash, newId = newRecord.Id },
            transaction,
            cancellationToken: cancellationToken));

        if (updated is null)
        {
            // 竞争失败时重新读取实际状态；Read Committed 下这条语句能看到
            // 已提交的并发轮换结果，宽限判定必须基于数据库中的 used_at。
            var check = $"""
                SELECT {SelectColumns}
                FROM identity.refresh_tokens
                WHERE token_hash = @oldTokenHash
                """;

            var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
                check,
                new { oldTokenHash },
                transaction,
                cancellationToken: cancellationToken));

            return new RefreshTokenRotation(
                null,
                Replay: row?.UsedAt is not null,
                Exists: row is not null,
                UsedAt: row?.UsedAt);
        }

        const string insert = """
            INSERT INTO identity.refresh_tokens
                (id, token_hash, family_id, client_id, user_id, sid, resource_identifier,
                 scope, nonce, auth_time, amr, created_at, expires_at)
            VALUES
                (@Id, @TokenHash, @FamilyId, @ClientId, @UserId, @Sid, @ResourceIdentifier,
                 @Scope, @Nonce, @AuthTime, CAST(@Amr AS jsonb), @CreatedAt, @ExpiresAt)
            """;

        await connection.ExecuteAsync(new CommandDefinition(
            insert,
            ToParameters(newRecord),
            transaction,
            cancellationToken: cancellationToken));

        return new RefreshTokenRotation(newRecord, Replay: false, Exists: true, UsedAt: null);
    }

    public async Task<int> PurgeExpiredAsync(DateTimeOffset olderThan, CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM identity.refresh_tokens
            WHERE expires_at < @olderThan
               OR (revoked_at IS NOT NULL AND revoked_at < @olderThan)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { olderThan },
            cancellationToken: cancellationToken));
    }

    private static object ToParameters(RefreshTokenRecord record) => new
    {
        record.Id,
        record.TokenHash,
        record.FamilyId,
        record.ClientId,
        record.UserId,
        record.Sid,
        record.ResourceIdentifier,
        record.Scope,
        record.Nonce,
        record.AuthTime,
        Amr = JsonSerializer.Serialize(record.Amr),
        record.CreatedAt,
        record.ExpiresAt,
    };

    internal sealed class Row
    {
        public Guid Id { get; set; }
        public string TokenHash { get; set; } = string.Empty;
        public Guid FamilyId { get; set; }
        public string ClientId { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public Guid Sid { get; set; }
        public string ResourceIdentifier { get; set; } = string.Empty;
        public string Scope { get; set; } = string.Empty;
        public string? Nonce { get; set; }
        public DateTimeOffset AuthTime { get; set; }
        public string? AmrJson { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? UsedAt { get; set; }
        public Guid? RotatedTo { get; set; }
        public DateTimeOffset? RevokedAt { get; set; }
        public DateTimeOffset? ReuseDetectedAt { get; set; }

        public RefreshTokenRecord ToRecord()
            => new(
                Id,
                TokenHash,
                FamilyId,
                ClientId,
                UserId,
                Sid,
                ResourceIdentifier,
                Scope,
                Nonce,
                AuthTime,
                ParseAmr(AmrJson),
                CreatedAt,
                ExpiresAt,
                UsedAt,
                RotatedTo,
                RevokedAt,
                ReuseDetectedAt);
    }

    private static IReadOnlyList<string> ParseAmr(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
