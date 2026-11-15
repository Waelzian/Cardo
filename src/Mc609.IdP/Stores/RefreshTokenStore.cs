using System.Text.Json;
using Dapper;
using Npgsql;

namespace Mc609.IdP.Stores;

/// <summary>refresh token 存储。轮换用条件 UPDATE 抢占旧令牌，插入新令牌在同一事务内完成。</summary>
public sealed class RefreshTokenStore(NpgsqlDataSource dataSource)
{
    private const string SelectColumns = """
        id, token_hash, family_id, client_id, user_id, sid, resource_identifier,
        scope, nonce, auth_time, amr::text AS amr_json, created_at, expires_at,
        used_at, rotated_to, revoked_at, reuse_detected_at
        """;

    public async Task CreateAsync(RefreshTokenRecord record, CancellationToken cancellationToken)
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

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            ToParameters(record),
            cancellationToken: cancellationToken));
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

    /// <summary>原子轮换：旧 token 标记 used，插入新 token。旧 token 已被用掉时返回 Replay=true。</summary>
    public async Task<RefreshTokenRotation> RotateAsync(
        string oldTokenHash,
        RefreshTokenRecord newRecord,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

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
            await transaction.RollbackAsync(cancellationToken);

            const string check = """
                SELECT used_at
                FROM identity.refresh_tokens
                WHERE token_hash = @oldTokenHash
                """;

            var usedAt = await connection.QuerySingleOrDefaultAsync<DateTime?>(new CommandDefinition(
                check,
                new { oldTokenHash },
                cancellationToken: cancellationToken));

            return new RefreshTokenRotation(null, Replay: usedAt is not null, Exists: usedAt is not null);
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

        await transaction.CommitAsync(cancellationToken);
        return new RefreshTokenRotation(newRecord, Replay: false, Exists: true);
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
