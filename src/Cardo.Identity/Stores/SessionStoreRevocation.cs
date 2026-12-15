using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

public sealed partial class SessionStore
{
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
}
