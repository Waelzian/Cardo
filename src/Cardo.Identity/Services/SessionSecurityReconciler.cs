using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cardo.Identity.Services;

public sealed record SessionReconcileOutcome(int ExpiredSessions, int MfaRevokedUsers);

/// <summary>
/// 安全设置变更后的存量会话回溯：收紧绝对寿命、撤销已过期会话，
/// MFA 策略/因子变化时撤销无法满足新策略的用户的全部会话。
/// 会话行与派生令牌在同一事务内撤销。
/// </summary>
public sealed class SessionSecurityReconciler(
    CardoDbContext db,
    NpgsqlDataSource dataSource,
    UserService users,
    SessionRevocationService revocations,
    IClock clock)
{
    public async Task<SessionReconcileOutcome> ReconcileAsync(
        SecuritySettings before,
        SecuritySettings after,
        CancellationToken cancellationToken)
    {
        var expired = await ClampAbsoluteLifetimeAsync(
            after.Session.AbsoluteLifetime,
            cancellationToken);

        var mfaChanged = before.Mfa.Policy != after.Mfa.Policy
                         || before.Mfa.TotpEnabled != after.Mfa.TotpEnabled
                         || before.Mfa.PasskeyEnabled != after.Mfa.PasskeyEnabled
                         || before.Mfa.PasskeySatisfiesMfa != after.Mfa.PasskeySatisfiesMfa;

        var revokedUsers = 0;

        if (mfaChanged)
        {
            var candidates = await db.Users
                .AsNoTracking()
                .Where(x => x.Status == UserStatuses.Active)
                .ToListAsync(cancellationToken);

            foreach (var user in candidates)
            {
                if (!MfaPolicy.IsRequired(user, after))
                {
                    continue;
                }

                var hasTotp = after.Mfa.TotpEnabled
                              && await users.HasTotpAsync(user.Id, cancellationToken);
                var hasPasskey = after.Mfa.PasskeyEnabled
                                 && await users.HasPasskeyAsync(user.Id, cancellationToken);
                var satisfies = hasTotp || (hasPasskey && after.Mfa.PasskeySatisfiesMfa);

                if (satisfies)
                {
                    continue;
                }

                await revocations.RevokeAllExceptAsync(user.Id, null, cancellationToken);
                revokedUsers++;
            }
        }

        return new SessionReconcileOutcome(expired, revokedUsers);
    }

    private async Task<int> ClampAbsoluteLifetimeAsync(
        TimeSpan absoluteLifetime,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE identity.sessions
            SET absolute_expires_at = LEAST(absolute_expires_at, created_at + @absoluteLifetime)
            WHERE revoked_at IS NULL
            """,
            new { absoluteLifetime },
            transaction,
            cancellationToken: cancellationToken));

        var sids = (await connection.QueryAsync<Guid>(new CommandDefinition(
                """
                UPDATE identity.sessions
                SET revoked_at = @now
                WHERE revoked_at IS NULL AND absolute_expires_at <= @now
                RETURNING sid
                """,
                new { now = clock.UtcNow },
                transaction,
                cancellationToken: cancellationToken)))
            .ToList();

        // 逐会话撤销派生令牌；会话行已在上面的 UPDATE 中撤销。
        foreach (var sid in sids)
        {
            await revocations.RevokeBySidAsync(sid, null, cancellationToken, transaction);
        }

        await transaction.CommitAsync(cancellationToken);
        return sids.Count;
    }
}
