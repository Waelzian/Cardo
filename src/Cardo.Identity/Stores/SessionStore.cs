using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>
/// 会话表的唯一写入方。所有写操作都是单条原子语句，不做"先查再改"。
/// 见 docs/数据访问约定.md 第 4 节。
/// </summary>
public sealed class SessionStore(NpgsqlDataSource dataSource)
{
    private const string SelectColumns = """
        sid, handle, user_id, ip, user_agent, device, browser, os, auth_method,
        amr::text AS amr_json, created_at, last_seen_at, expires_at, absolute_expires_at,
        elevated_at, elevated_method, revoked_at
        """;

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
              FOR SHARE
              """
            : $"""
              SELECT s.sid
              FROM identity.sessions s
              WHERE s.sid = @sid AND s.revoked_at IS NULL AND s.absolute_expires_at > now()
              {adminDeadline}
              FOR SHARE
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

    public async Task<IReadOnlyList<SessionRecord>> ListActiveAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.sessions
            WHERE user_id = @userId AND revoked_at IS NULL
              AND expires_at > now() AND absolute_expires_at > now()
            ORDER BY last_seen_at DESC
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<SessionRow>(new CommandDefinition(
            sql,
            new { userId },
            cancellationToken: cancellationToken));

        return rows.Select(x => x.ToRecord()).ToList();
    }

    /// <summary>
    /// 会话页可见集合：未撤销且绝对未过期，包含空闲过期但 refresh 仍可用的会话。
    /// 账号切换仍只使用 <see cref="ListActiveAsync"/>。
    /// </summary>
    public async Task<IReadOnlyList<SessionVisibility>> ListVisibleAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns},
                EXISTS (
                    SELECT 1
                    FROM identity.refresh_tokens t
                    WHERE t.sid = identity.sessions.sid
                      AND t.revoked_at IS NULL
                      AND t.used_at IS NULL
                      AND t.expires_at > now()
                ) AS refreshable
            FROM identity.sessions
            WHERE user_id = @userId AND revoked_at IS NULL
              AND absolute_expires_at > now()
            ORDER BY last_seen_at DESC
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<VisibleSessionRow>(new CommandDefinition(
            sql,
            new { userId },
            cancellationToken: cancellationToken));

        return rows
            .Select(x => new SessionVisibility(x.ToRecord(), x.Refreshable))
            .ToList();
    }

    /// <summary>
    /// 结束单个会话。<paramref name="ownerUserId"/> 为空表示管理员操作，
    /// 否则只有会话所属用户本人可以结束。
    /// </summary>
    public async Task<bool> RevokeAsync(
        Guid sid,
        Guid? ownerUserId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        const string sql = """
            UPDATE identity.sessions
            SET revoked_at = now()
            WHERE sid = @sid AND revoked_at IS NULL
              AND (@ownerUserId::uuid IS NULL OR user_id = @ownerUserId)
            """;

        return await ExecuteAsync(
            sql,
            new { sid, ownerUserId },
            cancellationToken,
            transaction) > 0;
    }

    /// <summary>
    /// 按对外 handle 撤销会话，返回被撤销的 sid（用于同时撤销派生令牌）；null 表示未命中。
    /// handle 与 sid 解耦，列表接口泄露 handle 不构成会话接管。
    /// </summary>
    public async Task<Guid?> RevokeByHandleAsync(
        Guid handle,
        Guid? ownerUserId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        const string sql = """
            UPDATE identity.sessions
            SET revoked_at = now()
            WHERE handle = @handle AND revoked_at IS NULL
              AND (@ownerUserId::uuid IS NULL OR user_id = @ownerUserId)
            RETURNING sid
            """;

        if (transaction is not null)
        {
            return await transaction.Connection!.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
                sql,
                new { handle, ownerUserId },
                transaction,
                cancellationToken: cancellationToken));
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            sql,
            new { handle, ownerUserId },
            cancellationToken: cancellationToken));
    }

    /// <summary>
    /// 撤销某个用户的全部会话，可保留一个（例如"结束其他设备"）。
    /// 停用、删除、重置 MFA 时调用，需要与 EF 写入同事务时传入 <paramref name="transaction"/>。
    /// </summary>
    public async Task<int> RevokeAllAsync(
        Guid userId,
        Guid? exceptSid,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        const string sql = """
            UPDATE identity.sessions
            SET revoked_at = now()
            WHERE user_id = @userId AND revoked_at IS NULL
              AND (@exceptSid::uuid IS NULL OR sid <> @exceptSid)
            """;

        return await ExecuteAsync(
            sql,
            new { userId, exceptSid },
            cancellationToken,
            transaction);
    }

    /// <summary>清理已过期或已撤销的历史行，避免表无限增长。</summary>
    public async Task<int> PurgeExpiredAsync(DateTimeOffset olderThan, CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM identity.sessions s
            WHERE (s.expires_at < @olderThan
                   OR s.absolute_expires_at < @olderThan
                   OR (s.revoked_at IS NOT NULL AND s.revoked_at < @olderThan))
              AND NOT EXISTS (
                  SELECT 1
                  FROM identity.refresh_tokens t
                  WHERE t.sid = s.sid
                    AND t.revoked_at IS NULL
                    AND t.used_at IS NULL
                    AND t.expires_at > now()
              )
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { olderThan },
            cancellationToken: cancellationToken));
    }

    private async Task<int> ExecuteAsync(
        string sql,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
    {
        if (transaction is not null)
        {
            return await transaction.Connection!.ExecuteAsync(new CommandDefinition(
                sql,
                parameters,
                transaction,
                cancellationToken: cancellationToken));
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken));
    }

    public sealed record SessionVisibility(SessionRecord Session, bool Refreshable);

    internal sealed class VisibleSessionRow : SessionRow
    {
        public bool Refreshable { get; set; }
    }

    internal class SessionRow
    {
        public Guid Sid { get; set; }

        public Guid Handle { get; set; }

        public Guid UserId { get; set; }

        public string? Ip { get; set; }

        public string? UserAgent { get; set; }

        public string? Device { get; set; }

        public string? Browser { get; set; }

        public string? Os { get; set; }

        public string AuthMethod { get; set; } = string.Empty;

        public string? AmrJson { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset LastSeenAt { get; set; }

        public DateTimeOffset ExpiresAt { get; set; }

        public DateTimeOffset AbsoluteExpiresAt { get; set; }

        public DateTimeOffset? ElevatedAt { get; set; }

        public string? ElevatedMethod { get; set; }

        public DateTimeOffset? RevokedAt { get; set; }

        public SessionRecord ToRecord()
        {
            string[] amr;
            try
            {
                amr = string.IsNullOrWhiteSpace(AmrJson)
                    ? []
                    : JsonSerializer.Deserialize<string[]>(AmrJson) ?? [];
            }
            catch (JsonException)
            {
                amr = [];
            }

            return new SessionRecord(
                Sid,
                Handle,
                UserId,
                Ip,
                UserAgent,
                Device,
                Browser,
                Os,
                AuthMethod,
                amr,
                CreatedAt,
                LastSeenAt,
                ExpiresAt,
                AbsoluteExpiresAt,
                ElevatedAt,
                ElevatedMethod,
                RevokedAt);
        }
    }
}
