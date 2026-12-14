using Cardo.Identity.Stores;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>
/// 会话撤销的统一事务入口：会话行与派生令牌在同一 Npgsql 事务内撤销。
/// 自助撤销、管理员撤销、绝对过期与因子删除都走这里；登录轮换保留
/// “不 expire authorization_requests”的专用语义，仍由 SessionRotationService 处理。
/// </summary>
public sealed class SessionRevocationService(
    SessionStore sessions,
    TokenRevocationStore revocations,
    NpgsqlDataSource dataSource)
{
    public async Task<bool> RevokeBySidAsync(
        Guid sid,
        Guid? ownerUserId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        if (transaction is not null)
        {
            return await RevokeBySidCoreAsync(sid, ownerUserId, cancellationToken, transaction);
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var owned = await connection.BeginTransactionAsync(cancellationToken);
        var revoked = await RevokeBySidCoreAsync(sid, ownerUserId, cancellationToken, owned);
        await owned.CommitAsync(cancellationToken);
        return revoked;
    }

    public async Task<Guid?> RevokeByHandleAsync(
        Guid handle,
        Guid? ownerUserId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        if (transaction is not null)
        {
            return await RevokeByHandleCoreAsync(handle, ownerUserId, cancellationToken, transaction);
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var owned = await connection.BeginTransactionAsync(cancellationToken);
        var sid = await RevokeByHandleCoreAsync(handle, ownerUserId, cancellationToken, owned);
        await owned.CommitAsync(cancellationToken);
        return sid;
    }

    /// <summary>
    /// 撤销用户除当前会话外的全部会话与令牌。用于自助删除 MFA 因子；
    /// 当前会话保留，避免操作者被立即登出。
    /// </summary>
    public async Task<int> RevokeAllExceptAsync(
        Guid userId,
        Guid? exceptSid,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        if (transaction is not null)
        {
            return await RevokeAllExceptCoreAsync(userId, exceptSid, cancellationToken, transaction);
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var owned = await connection.BeginTransactionAsync(cancellationToken);
        var count = await RevokeAllExceptCoreAsync(userId, exceptSid, cancellationToken, owned);
        await owned.CommitAsync(cancellationToken);
        return count;
    }

    private async Task<bool> RevokeBySidCoreAsync(
        Guid sid,
        Guid? ownerUserId,
        CancellationToken cancellationToken,
        NpgsqlTransaction transaction)
    {
        var revoked = await sessions.RevokeAsync(sid, ownerUserId, cancellationToken, transaction);
        await revocations.RevokeBySessionAsync(sid, cancellationToken, transaction);
        return revoked;
    }

    private async Task<Guid?> RevokeByHandleCoreAsync(
        Guid handle,
        Guid? ownerUserId,
        CancellationToken cancellationToken,
        NpgsqlTransaction transaction)
    {
        var sid = await sessions.RevokeByHandleAsync(handle, ownerUserId, cancellationToken, transaction);

        if (sid is { } value)
        {
            await revocations.RevokeBySessionAsync(value, cancellationToken, transaction);
        }

        return sid;
    }

    private async Task<int> RevokeAllExceptCoreAsync(
        Guid userId,
        Guid? exceptSid,
        CancellationToken cancellationToken,
        NpgsqlTransaction transaction)
    {
        var connection = transaction.Connection
                         ?? throw new InvalidOperationException("撤销事务没有关联连接。");

        var sids = (await connection.QueryAsync<Guid>(new CommandDefinition(
                """
                SELECT sid
                FROM identity.sessions
                WHERE user_id = @userId AND revoked_at IS NULL
                  AND (@exceptSid::uuid IS NULL OR sid <> @exceptSid)
                """,
                new { userId, exceptSid },
                transaction,
                cancellationToken: cancellationToken)))
            .Distinct()
            .ToList();

        var count = await sessions.RevokeAllAsync(userId, exceptSid, cancellationToken, transaction);

        foreach (var sid in sids)
        {
            await revocations.RevokeBySessionAsync(sid, cancellationToken, transaction);
        }

        return count;
    }
}
