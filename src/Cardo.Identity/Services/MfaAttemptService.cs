using Cardo.Platform;
using Cardo.Identity.Settings;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>
/// 账号级 MFA 失败计数与锁定。计数落库，进程重启不重置；
/// 锁定期间即使密码正确也拒绝进入第二因素。
/// </summary>
public sealed class MfaAttemptService(
    IdpDbContext db,
    NpgsqlDataSource dataSource,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public const int MaxFailures = 5;

    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    public async Task EnsureNotLockedAsync(User user, string? ip, CancellationToken cancellationToken)
    {
        if (user.MfaLockedUntil is not { } lockedUntil)
        {
            return;
        }

        if (lockedUntil > clock.UtcNow)
        {
            await audit.WriteAsync(
                "auth.mfa.locked",
                user.Id,
                user.UserName,
                "user",
                user.Id.ToString(),
                $$"""{"until":"{{lockedUntil:O}}"}""",
                ip,
                cancellationToken);

            throw BusinessErrorException.Forbidden(
                "mfa_locked",
                "多因素认证失败次数过多，请稍后再试。",
                new Dictionary<string, object?> { ["lockedUntil"] = lockedUntil });
        }

        // 锁定已过期，重新开始计数。
        user.MfaFailedCount = 0;
        user.MfaLockedUntil = null;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>记录一次 MFA 失败；达到阈值时锁定账号并返回 true。计数使用单条原子 UPDATE。</summary>
    public async Task<bool> RegisterFailureAsync(
        User user,
        string method,
        string? ip,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.users
            SET mfa_failed_count = mfa_failed_count + 1,
                mfa_locked_until = CASE
                    WHEN mfa_failed_count + 1 >= @maxFailures
                        THEN @now + CAST(@lockDuration AS interval)
                    ELSE mfa_locked_until
                END,
                updated_at = @now
            WHERE id = @userId
            RETURNING mfa_failed_count AS failed_count, mfa_locked_until AS locked_until
            """;

        var now = clock.UtcNow;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleAsync<MfaFailureRow>(new CommandDefinition(
            sql,
            new
            {
                userId = user.Id,
                maxFailures = MaxFailures,
                now,
                lockDuration = LockDuration,
            },
            cancellationToken: cancellationToken));

        user.MfaFailedCount = row.FailedCount;
        user.MfaLockedUntil = row.LockedUntil;
        user.UpdatedAt = now;

        var locked = row.FailedCount >= MaxFailures;
        var detail = $$"""{"method":"{{method}}","failedCount":{{row.FailedCount}},"remaining":{{Math.Max(0, MaxFailures - row.FailedCount)}}}""";

        await audit.WriteAsync(
            "auth.mfa.failed",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            detail,
            ip,
            cancellationToken);

        if (locked)
        {
            await audit.WriteAsync(
                "auth.mfa.locked",
                user.Id,
                user.UserName,
                "user",
                user.Id.ToString(),
                $$"""{"until":"{{user.MfaLockedUntil:O}}"}""",
                ip,
                cancellationToken);
        }

        return locked;
    }

    private sealed class MfaFailureRow
    {
        public int FailedCount { get; set; }

        public DateTimeOffset? LockedUntil { get; set; }
    }

    public async Task ResetAsync(User user, CancellationToken cancellationToken)
    {
        if (user.MfaFailedCount == 0 && user.MfaLockedUntil is null)
        {
            return;
        }

        user.MfaFailedCount = 0;
        user.MfaLockedUntil = null;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }
}
