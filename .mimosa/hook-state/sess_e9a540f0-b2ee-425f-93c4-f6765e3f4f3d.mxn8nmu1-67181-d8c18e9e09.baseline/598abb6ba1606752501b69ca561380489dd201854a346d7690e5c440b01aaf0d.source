using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>授权请求状态机存储。Dapper 独占写入，所有状态迁移都是条件原子 UPDATE。</summary>
public sealed class AuthorizationRequestStore(NpgsqlDataSource dataSource)
{
    private const string SelectColumns = """
        request_id, client_db_id, client_id, user_id, sid, redirect_uri,
        requested_scope, granted_scope, resource_identifier, state, nonce,
        code_challenge, code_challenge_method, prompt, max_age, browser_nonce,
        status, offline_access_granted, auth_time, amr::text AS amr_json,
        created_at, expires_at, consumed_at
        """;

    public async Task CreateAsync(AuthorizationRequestRecord record, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO identity.authorization_requests
                (request_id, client_db_id, client_id, user_id, sid, redirect_uri,
                 requested_scope, granted_scope, resource_identifier, state, nonce,
                 code_challenge, code_challenge_method, prompt, max_age, browser_nonce,
                 status, offline_access_granted, auth_time, amr, created_at, expires_at)
            VALUES
                (@RequestId, @ClientDbId, @ClientId, @UserId, @Sid, @RedirectUri,
                 @RequestedScope, @GrantedScope, @ResourceIdentifier, @State, @Nonce,
                 @CodeChallenge, @CodeChallengeMethod, @Prompt, @MaxAge, @BrowserNonce,
                 @Status, @OfflineAccessGranted, @AuthTime, CAST(@Amr AS jsonb),
                 @CreatedAt, @ExpiresAt)
            ON CONFLICT (request_id) DO NOTHING
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            ToParameters(record),
            cancellationToken: cancellationToken));
    }

    public async Task<AuthorizationRequestRecord?> FindAsync(
        Guid requestId,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.authorization_requests
            WHERE request_id = @requestId
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { requestId },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    /// <summary>
    /// 绑定请求到当前用户。sid 保留请求创建时的会话，不在这里覆盖：
    /// 它是判断“重认证是否产生了新会话”的依据。
    /// </summary>
    public async Task<bool> BindUserAsync(
        Guid requestId,
        Guid userId,
        DateTimeOffset authTime,
        IReadOnlyList<string> amr,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.authorization_requests
            SET user_id = @userId,
                auth_time = @authTime,
                amr = CAST(@Amr AS jsonb)
            WHERE request_id = @requestId
              AND status = 'pending'
              AND expires_at > now()
              AND (user_id IS NULL OR user_id = @userId)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { requestId, userId, authTime, Amr = SerializeAmr(amr) },
            cancellationToken: cancellationToken)) > 0;
    }

    public async Task<bool> MarkApprovedAsync(
        Guid requestId,
        string grantedScope,
        bool offlineAccessGranted,
        Guid userId,
        DateTimeOffset authTime,
        IReadOnlyList<string> amr,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.authorization_requests
            SET status = 'approved',
                granted_scope = @grantedScope,
                offline_access_granted = @offlineAccessGranted,
                user_id = @userId,
                auth_time = @authTime,
                amr = CAST(@Amr AS jsonb)
            WHERE request_id = @requestId
              AND status = 'pending'
              AND expires_at > now()
              AND (user_id IS NULL OR user_id = @userId)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                requestId,
                grantedScope,
                offlineAccessGranted,
                userId,
                authTime,
                Amr = SerializeAmr(amr),
            },
            cancellationToken: cancellationToken)) > 0;
    }
    public async Task<bool> MarkDeniedAsync(Guid requestId, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.authorization_requests
            SET status = 'denied'
            WHERE request_id = @requestId AND status = 'pending' AND expires_at > now()
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { requestId },
            cancellationToken: cancellationToken)) > 0;
    }

    /// <summary>
    /// 抢占交互请求，成功后才能签发授权码。
    /// pending（自动发码）和 approved（用户同意后发码）都必须在同一原子操作中消费。
    /// </summary>
    public async Task<bool> TryClaimAsync(Guid requestId, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.authorization_requests
            SET status = 'consumed', consumed_at = now()
            WHERE request_id = @requestId
              AND status IN ('pending', 'approved')
              AND expires_at > now()
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { requestId },
            cancellationToken: cancellationToken)) > 0;
    }

    public async Task<int> PurgeExpiredAsync(DateTimeOffset olderThan, CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM identity.authorization_requests
            WHERE expires_at < @olderThan
               OR (status IN ('consumed', 'denied', 'expired') AND created_at < @olderThan)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { olderThan },
            cancellationToken: cancellationToken));
    }

    private static object ToParameters(AuthorizationRequestRecord record) => new
    {
        record.RequestId,
        record.ClientDbId,
        record.ClientId,
        record.UserId,
        record.Sid,
        record.RedirectUri,
        record.RequestedScope,
        record.GrantedScope,
        record.ResourceIdentifier,
        record.State,
        record.Nonce,
        record.CodeChallenge,
        record.CodeChallengeMethod,
        record.Prompt,
        record.MaxAge,
        record.BrowserNonce,
        record.Status,
        record.OfflineAccessGranted,
        record.AuthTime,
        Amr = SerializeAmr(record.Amr),
        record.CreatedAt,
        record.ExpiresAt,
    };

    private static string SerializeAmr(IReadOnlyList<string> amr)
        => JsonSerializer.Serialize(amr);

    internal sealed class Row
    {
        public Guid RequestId { get; set; }
        public Guid ClientDbId { get; set; }
        public string ClientId { get; set; } = string.Empty;
        public Guid? UserId { get; set; }
        public Guid? Sid { get; set; }
        public string RedirectUri { get; set; } = string.Empty;
        public string RequestedScope { get; set; } = string.Empty;
        public string? GrantedScope { get; set; }
        public string? ResourceIdentifier { get; set; }
        public string? State { get; set; }
        public string? Nonce { get; set; }
        public string? CodeChallenge { get; set; }
        public string? CodeChallengeMethod { get; set; }
        public string? Prompt { get; set; }
        public int? MaxAge { get; set; }
        public string BrowserNonce { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public bool OfflineAccessGranted { get; set; }
        public DateTimeOffset? AuthTime { get; set; }
        public string? AmrJson { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? ConsumedAt { get; set; }

        public AuthorizationRequestRecord ToRecord()
            => new(
                RequestId,
                ClientDbId,
                ClientId,
                UserId,
                Sid,
                RedirectUri,
                RequestedScope,
                GrantedScope,
                ResourceIdentifier,
                State,
                Nonce,
                CodeChallenge,
                CodeChallengeMethod,
                Prompt,
                MaxAge,
                BrowserNonce,
                Status,
                OfflineAccessGranted,
                AuthTime,
                ParseAmr(AmrJson),
                CreatedAt,
                ExpiresAt,
                ConsumedAt);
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
