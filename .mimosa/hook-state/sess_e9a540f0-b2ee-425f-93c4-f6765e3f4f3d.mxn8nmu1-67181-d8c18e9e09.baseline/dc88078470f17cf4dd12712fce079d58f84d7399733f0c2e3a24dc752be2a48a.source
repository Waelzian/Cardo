using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>授权码存储。兑换是单条条件 UPDATE，重复兑换会返回 Replay 供调用方撤销令牌族。</summary>
public sealed class AuthorizationCodeStore(NpgsqlDataSource dataSource)
{
    private const string SelectColumns = """
        id, code_hash, client_id, user_id, sid, redirect_uri, scope,
        resource_identifier, nonce, code_challenge, code_challenge_method,
        offline_access_granted, auth_time, amr::text AS amr_json, family_id,
        created_at, expires_at, used_at
        """;

    public async Task CreateAsync(AuthorizationCodeRecord record, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO identity.authorization_codes
                (id, code_hash, client_id, user_id, sid, redirect_uri, scope,
                 resource_identifier, nonce, code_challenge, code_challenge_method,
                 offline_access_granted, auth_time, amr, family_id, created_at, expires_at)
            VALUES
                (@Id, @CodeHash, @ClientId, @UserId, @Sid, @RedirectUri, @Scope,
                 @ResourceIdentifier, @Nonce, @CodeChallenge, @CodeChallengeMethod,
                 @OfflineAccessGranted, @AuthTime, CAST(@Amr AS jsonb), @FamilyId,
                 @CreatedAt, @ExpiresAt)
            ON CONFLICT (id) DO NOTHING
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                record.Id,
                record.CodeHash,
                record.ClientId,
                record.UserId,
                record.Sid,
                record.RedirectUri,
                record.Scope,
                record.ResourceIdentifier,
                record.Nonce,
                record.CodeChallenge,
                record.CodeChallengeMethod,
                record.OfflineAccessGranted,
                record.AuthTime,
                Amr = JsonSerializer.Serialize(record.Amr),
                record.FamilyId,
                record.CreatedAt,
                record.ExpiresAt,
            },
            cancellationToken: cancellationToken));
    }

    /// <summary>撤销/回滚刚插入的授权码；用于请求已被消费时清理。</summary>
    public async Task DeleteAsync(string codeHash, CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM identity.authorization_codes WHERE code_hash = @codeHash
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { codeHash },
            cancellationToken: cancellationToken));
    }

    public async Task<AuthorizationCodeRecord?> FindAsync(
        string codeHash,
        CancellationToken cancellationToken)
    {        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.authorization_codes
            WHERE code_hash = @codeHash
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { codeHash },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    /// <summary>原子兑换。必须在令牌签发事务内执行；返回 Replay=true 表示码已被使用过。</summary>
    public async Task<AuthorizationCodeRedemption> RedeemAsync(
        string codeHash,
        string clientId,
        string redirectUri,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var connection = transaction.Connection
                         ?? throw new InvalidOperationException("令牌事务没有关联连接。");

        const string update = $"""
            UPDATE identity.authorization_codes
            SET used_at = now()
            WHERE code_hash = @codeHash
              AND client_id = @clientId
              AND redirect_uri = @redirectUri
              AND used_at IS NULL
              AND expires_at > now()
            RETURNING {SelectColumns}
            """;

        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            update,
            new { codeHash, clientId, redirectUri },
            transaction,
            cancellationToken: cancellationToken));

        if (row is not null)
        {
            return new AuthorizationCodeRedemption(row.ToRecord(), Replay: false, Exists: true);
        }

        const string check = """
            SELECT used_at
            FROM identity.authorization_codes
            WHERE code_hash = @codeHash
            """;

        var usedAt = await connection.QuerySingleOrDefaultAsync<DateTime?>(new CommandDefinition(
            check,
            new { codeHash },
            transaction,
            cancellationToken: cancellationToken));

        return new AuthorizationCodeRedemption(null, Replay: usedAt is not null, Exists: usedAt is not null);
    }

    public async Task<int> PurgeExpiredAsync(DateTimeOffset olderThan, CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM identity.authorization_codes
            WHERE expires_at < @olderThan
               OR (used_at IS NOT NULL AND used_at < @olderThan)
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
        public string CodeHash { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public Guid UserId { get; set; }
        public Guid Sid { get; set; }
        public string RedirectUri { get; set; } = string.Empty;
        public string Scope { get; set; } = string.Empty;
        public string? ResourceIdentifier { get; set; }
        public string? Nonce { get; set; }
        public string CodeChallenge { get; set; } = string.Empty;
        public string CodeChallengeMethod { get; set; } = string.Empty;
        public bool OfflineAccessGranted { get; set; }
        public DateTimeOffset AuthTime { get; set; }
        public string? AmrJson { get; set; }
        public Guid FamilyId { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? UsedAt { get; set; }

        public AuthorizationCodeRecord ToRecord()
            => new(
                Id,
                CodeHash,
                ClientId,
                UserId,
                Sid,
                RedirectUri,
                Scope,
                ResourceIdentifier,
                Nonce,
                CodeChallenge,
                CodeChallengeMethod,
                OfflineAccessGranted,
                AuthTime,
                ParseAmr(AmrJson),
                FamilyId,
                CreatedAt,
                ExpiresAt,
                UsedAt);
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
