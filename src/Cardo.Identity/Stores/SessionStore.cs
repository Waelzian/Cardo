using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>
/// 会话表的唯一写入方。所有写操作都是单条原子语句，不做"先查再改"。
/// 数据访问分层见 AGENTS.md。
/// </summary>
public sealed partial class SessionStore
{
    private const string SelectColumns = """
        sid, handle, user_id, ip, user_agent, device, browser, os, auth_method,
        amr::text AS amr_json, created_at, last_seen_at, expires_at, absolute_expires_at,
        elevated_at, elevated_method, revoked_at
        """;

    private readonly NpgsqlDataSource dataSource;

    public SessionStore(NpgsqlDataSource dataSource)
    {
        this.dataSource = dataSource;
    }

    public async Task CreateAsync(SessionRecord session, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO identity.sessions
                (sid, handle, user_id, ip, user_agent, device, browser, os, auth_method, amr,
                 created_at, last_seen_at, expires_at, absolute_expires_at)
            VALUES
                (@Sid, @Handle, @UserId, @Ip, @UserAgent, @Device, @Browser, @Os, @AuthMethod,
                 CAST(@Amr AS jsonb), @CreatedAt, @LastSeenAt, @ExpiresAt, @AbsoluteExpiresAt)
            ON CONFLICT (sid) DO NOTHING
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var affected = await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                session.Sid,
                session.Handle,
                session.UserId,
                session.Ip,
                session.UserAgent,
                session.Device,
                session.Browser,
                session.Os,
                session.AuthMethod,
                Amr = JsonSerializer.Serialize(session.Amr),
                session.CreatedAt,
                session.LastSeenAt,
                session.ExpiresAt,
                session.AbsoluteExpiresAt,
            },
            cancellationToken: cancellationToken));

        if (affected == 0)
        {
            // sid 冲突时 INSERT 被忽略；不能假装会话已创建。
            throw new InvalidOperationException("会话 sid 冲突，未能创建会话。");
        }
    }

    public Task<SessionRecord?> FindActiveAsync(Guid sid, CancellationToken cancellationToken)
        => FindAsync(sid, activeOnly: true, transaction: null, cancellationToken: cancellationToken);

    public Task<SessionRecord?> FindActiveAsync(
        Guid sid,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
        => FindAsync(sid, activeOnly: true, transaction: transaction, cancellationToken: cancellationToken);

    /// <summary>
    /// 未显式撤销的会话，不检查自然过期。refresh token 与离线访问依赖这个语义。
    /// </summary>
    public Task<SessionRecord?> FindNotRevokedAsync(Guid sid, CancellationToken cancellationToken)
        => FindAsync(sid, activeOnly: false, transaction: null, cancellationToken: cancellationToken);

    public Task<SessionRecord?> FindNotRevokedAsync(
        Guid sid,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
        => FindAsync(sid, activeOnly: false, transaction: transaction, cancellationToken: cancellationToken);

    /// <summary>
    /// 在令牌签发事务内锁定会话行。退出登录会更新同一行，
    /// 因此签发与注销必须串行：要么先注销、签发失败，要么先签发、注销随后撤销新令牌。
    /// 管理员绝对寿命与控制台判定一致：会话用户当前持有 platform.admin 时，
    /// 受 created_at + 管理员绝对寿命 约束（无论创建时是否管理员）。
    /// </summary>
    public async Task<bool> LockForGrantAsync(
        Guid sid,
        bool requireActive,
        TimeSpan adminLifetime,
        string adminPermission,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var connection = transaction.Connection
                         ?? throw new InvalidOperationException("令牌事务没有关联连接。");

        const string adminDeadline = """
            AND (
                s.created_at + @adminLifetime > now()
                OR NOT EXISTS (
                    SELECT 1
                    FROM identity.role_assignments ra
                    JOIN identity.role_permissions rp ON rp.role_id = ra.role_id
                    WHERE rp.permission = @adminPermission
                      AND (ra.user_id = s.user_id
                           OR (ra.group_id IS NOT NULL AND EXISTS (
                               SELECT 1 FROM identity.group_members gm
                               WHERE gm.group_id = ra.group_id AND gm.user_id = s.user_id)))
                )
            )
            """;

        var sql = requireActive
            ? $"""
              SELECT s.sid
              FROM identity.sessions s
              WHERE s.sid = @sid AND s.revoked_at IS NULL
                AND s.expires_at > now() AND s.absolute_expires_at > now()
              {adminDeadline}
              FOR UPDATE
              """
            : $"""
              SELECT s.sid
              FROM identity.sessions s
              WHERE s.sid = @sid AND s.revoked_at IS NULL AND s.absolute_expires_at > now()
              {adminDeadline}
              FOR UPDATE
              """;

        var found = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            sql,
            new { sid, adminLifetime, adminPermission },
            transaction,
            cancellationToken: cancellationToken));

        return found is not null;
    }

    private async Task<SessionRecord?> FindAsync(
        Guid sid,
        bool activeOnly,
        NpgsqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        var sql = activeOnly
            ? $"""
              SELECT {SelectColumns}
              FROM identity.sessions
              WHERE sid = @sid AND revoked_at IS NULL
                AND expires_at > now() AND absolute_expires_at > now()
              """
            : $"""
              SELECT {SelectColumns}
              FROM identity.sessions
              WHERE sid = @sid AND revoked_at IS NULL AND absolute_expires_at > now()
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
            var row = await connection.QuerySingleOrDefaultAsync<SessionRow>(new CommandDefinition(
                sql,
                new { sid },
                transaction,
                cancellationToken: cancellationToken));

            return row?.ToRecord();
        }
        finally
        {
            if (owned)
            {
                await connection.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// 续期并推进最后活动时间。只更新尚未撤销的会话；返回 false 表示会话已不可用。
    /// </summary>
    public async Task<bool> TouchAsync(
        Guid sid,
        DateTimeOffset lastSeenAt,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.sessions
            SET last_seen_at = @lastSeenAt,
                expires_at = LEAST(@expiresAt, absolute_expires_at)
            WHERE sid = @sid AND revoked_at IS NULL
              AND expires_at > now() AND absolute_expires_at > now()
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var affected = await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { sid, lastSeenAt, expiresAt },
            cancellationToken: cancellationToken));

        return affected > 0;
    }

    /// <summary>
    /// offline_access 刷新时，若会话仅空闲过期但绝对寿命未到，重新激活空闲寿命。
    /// 必须在令牌签发事务内已锁定会话行后调用。
    /// </summary>
    public async Task<bool> ReactivateForRefreshAsync(
        Guid sid,
        DateTimeOffset now,
        DateTimeOffset expiresAt,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var connection = transaction.Connection
                         ?? throw new InvalidOperationException("令牌事务没有关联连接。");

        const string sql = """
            UPDATE identity.sessions
            SET last_seen_at = @now,
                expires_at = LEAST(@expiresAt, absolute_expires_at)
            WHERE sid = @sid AND revoked_at IS NULL AND absolute_expires_at > now()
            """;

        var affected = await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { sid, now, expiresAt },
            transaction,
            cancellationToken: cancellationToken));

        return affected > 0;
    }

    /// <summary>
    /// 记录一次敏感操作再认证。只影响 step-up 判定，不改变 auth_time、不轮换 sid。
    /// </summary>
    public async Task<bool> SetElevatedAsync(
        Guid sid,
        DateTimeOffset elevatedAt,
        string method,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.sessions
            SET elevated_at = @elevatedAt, elevated_method = @method
            WHERE sid = @sid AND revoked_at IS NULL
              AND expires_at > now() AND absolute_expires_at > now()
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var affected = await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { sid, elevatedAt, method },
            cancellationToken: cancellationToken));

        return affected > 0;
    }
}
