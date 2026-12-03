using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cardo.Identity.Services;

public sealed record SessionReconcileOutcome(int ExpiredSessions, int MfaRevokedSessions);

/// <summary>
/// 安全设置变更后的存量会话回溯：收紧绝对寿命、撤销已过期会话，
/// MFA 策略/因子变化时逐会话复核 AMR，撤销不再满足要求的会话与派生令牌。
/// </summary>
public sealed class SessionSecurityReconciler(
    CardoDbContext db,
    NpgsqlDataSource dataSource,
    UserService users,
    SessionStore sessions,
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

        var revokedSessions = 0;

        if (mfaChanged)
        {
            var activeUsers = await db.Users
                .AsNoTracking()
                .Where(x => x.Status == UserStatuses.Active)
                .ToListAsync(cancellationToken);

            foreach (var user in activeUsers)
            {
                var availability = MfaPolicy.CheckAvailability(
                    after.Mfa.TotpEnabled && await users.HasTotpAsync(user.Id, cancellationToken),
                    after.Mfa.PasskeyEnabled
                    && await users.HasMfaEligiblePasskeyAsync(user.Id, cancellationToken),
                    after.Mfa);

                if (!MfaPolicy.EffectiveRequired(user, after.Mfa, availability))
                {
                    continue;
                }

                var activeSessions = await sessions.ListActiveAsync(user.Id, cancellationToken);
                foreach (var session in activeSessions)
                {
                    if (MfaPolicy.SatisfiesSession(session.Amr, after.Mfa))
                    {
                        continue;
                    }

                    await revocations.RevokeBySidAsync(session.Sid, user.Id, cancellationToken);
                    revokedSessions++;
                }
            }
        }

        return new SessionReconcileOutcome(expired, revokedSessions);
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
