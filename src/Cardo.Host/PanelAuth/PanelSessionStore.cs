using Cardo.Data.Entities;
using Dapper;
using Npgsql;

namespace Cardo.Host.PanelAuth;

/// <summary>面板 BFF 会话的唯一读写入口。浏览器 Cookie 只携带随机 sid。</summary>
public sealed class PanelSessionStore(NpgsqlDataSource dataSource)
{
    private const string SelectColumns = """
        sid, user_id, user_name, display_name, email,
        access_token_protected, refresh_token_protected, id_token_protected,
        scope, access_token_expires_at, refresh_token_expires_at,
        auth_time, elevated_at, amr, break_glass,
        created_at, last_seen_at, expires_at, absolute_expires_at, revoked_at
        """;

    public async Task CreateAsync(PanelSession session, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO control.panel_sessions
                (sid, user_id, user_name, display_name, email,
                 access_token_protected, refresh_token_protected, id_token_protected,
                 scope, access_token_expires_at, refresh_token_expires_at,
                 auth_time, elevated_at, amr, break_glass,
                 created_at, last_seen_at, expires_at, absolute_expires_at)
            VALUES
                (@Sid, @UserId, @UserName, @DisplayName, @Email,
                 @AccessTokenProtected, @RefreshTokenProtected, @IdTokenProtected,
                 @Scope, @AccessTokenExpiresAt, @RefreshTokenExpiresAt,
                 @AuthTime, @ElevatedAt, @Amr, @BreakGlass,
                 @CreatedAt, @LastSeenAt, @ExpiresAt, @AbsoluteExpiresAt)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(sql, session, cancellationToken: cancellationToken));
    }

    public async Task<PanelSession?> FindActiveAsync(string sid, CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM control.panel_sessions
            WHERE sid = @sid
              AND revoked_at IS NULL
              AND expires_at > now()
              AND absolute_expires_at > now()
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<PanelSession>(
            new CommandDefinition(sql, new { sid }, cancellationToken: cancellationToken));
    }

    public async Task TouchAsync(
        string sid,
        DateTimeOffset now,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE control.panel_sessions
            SET last_seen_at = @now,
                expires_at = LEAST(@expiresAt, absolute_expires_at)
            WHERE sid = @sid AND revoked_at IS NULL
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { sid, now, expiresAt },
            cancellationToken: cancellationToken));
    }

    public async Task<bool> UpdateTokensAsync(
        string sid,
        string accessTokenProtected,
        string? refreshTokenProtected,
        string? idTokenProtected,
        string scope,
        DateTimeOffset accessTokenExpiresAt,
        DateTimeOffset? refreshTokenExpiresAt,
        DateTimeOffset? elevatedAt,
        string? amr,
        DateTimeOffset now,
        string? expectedRefreshTokenProtected,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE control.panel_sessions
            SET access_token_protected = @accessTokenProtected,
                refresh_token_protected = @refreshTokenProtected,
                id_token_protected = @idTokenProtected,
                scope = @scope,
                access_token_expires_at = @accessTokenExpiresAt,
                refresh_token_expires_at = @refreshTokenExpiresAt,
                elevated_at = COALESCE(@elevatedAt, elevated_at),
                amr = COALESCE(@amr, amr),
                last_seen_at = @now
            WHERE sid = @sid AND revoked_at IS NULL
              AND refresh_token_protected IS NOT DISTINCT FROM @expectedRefreshTokenProtected
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var affected = await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                sid,
                accessTokenProtected,
                refreshTokenProtected,
                idTokenProtected,
                scope,
                accessTokenExpiresAt,
                refreshTokenExpiresAt,
                elevatedAt,
                amr,
                now,
                expectedRefreshTokenProtected,
            },
            cancellationToken: cancellationToken));

        return affected > 0;
    }

    public async Task UpdateObservationAsync(
        string sid,
        DateTimeOffset? elevatedAt,
        string? amr,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE control.panel_sessions
            SET elevated_at = COALESCE(@elevatedAt, elevated_at),
                amr = COALESCE(@amr, amr),
                last_seen_at = @now
            WHERE sid = @sid AND revoked_at IS NULL
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { sid, elevatedAt, amr, now },
            cancellationToken: cancellationToken));
    }

    public async Task RevokeAsync(string sid, DateTimeOffset now, CancellationToken cancellationToken)    {
        const string sql = """
            UPDATE control.panel_sessions
            SET revoked_at = @now
            WHERE sid = @sid AND revoked_at IS NULL
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { sid, now },
            cancellationToken: cancellationToken));
    }

    public async Task RevokeAllForUserAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE control.panel_sessions
            SET revoked_at = @now
            WHERE user_id = @userId AND revoked_at IS NULL
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { userId, now },
            cancellationToken: cancellationToken));
    }

    public async Task<int> DeleteExpiredAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM control.panel_sessions
            WHERE absolute_expires_at < @cutoff
               OR (revoked_at IS NOT NULL AND revoked_at < @cutoff)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { cutoff },
            cancellationToken: cancellationToken));
    }
}
