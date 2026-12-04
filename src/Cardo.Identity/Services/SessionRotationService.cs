using Cardo.Identity.Security;
using Cardo.Identity.Settings;
using Cardo.Identity.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>
/// 交互登录成功后的会话轮换：只撤销本浏览器中同一用户的旧 sid 及其派生令牌，
/// 保留其他账号的会话（P3 修订）。旧活动账号若属于其他用户，会转入账号 jar。
/// </summary>
public sealed class SessionRotationService(
    AccountJarCookie jar,
    SessionStore sessions,
    TokenRevocationStore revocations,
    NpgsqlDataSource dataSource,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public async Task CommitLoginAsync(
        HttpContext context,
        Guid newSid,
        Guid userId,
        DateTimeOffset expiresAt,
        CancellationToken cancellationToken)
    {
        var activeSid = SessionCookie.Read(context);
        var entries = jar.Read(context);

        var previous = activeSid is { } sid && sid != newSid
            ? await sessions.FindActiveAsync(sid, cancellationToken)
            : null;

        var revokeSids = new List<Guid>();

        if (previous is not null && previous.UserId == userId)
        {
            revokeSids.Add(previous.Sid);
        }

        foreach (var entry in entries)
        {
            if (entry.UserId != userId
                || entry.Sid == newSid
                || revokeSids.Contains(entry.Sid))
            {
                continue;
            }

            var session = await sessions.FindNotRevokedAsync(entry.Sid, cancellationToken);
            if (session is not null && session.UserId == userId)
            {
                revokeSids.Add(entry.Sid);
            }
        }

        if (revokeSids.Count > 0)
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

            foreach (var revokeSid in revokeSids)
            {
                await sessions.RevokeAsync(revokeSid, userId, cancellationToken, transaction);
                await revocations.RevokeBySessionForRotationAsync(revokeSid, cancellationToken, transaction);
            }

            await transaction.CommitAsync(cancellationToken);

            await audit.WriteAsync(
                "auth.session.rotation_revoked",
                userId,
                null,
                "user",
                userId.ToString(),
                System.Text.Json.JsonSerializer.Serialize(
                    new { reason = "login_rotation", count = revokeSids.Count }),
                context.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);
        }

        var now = clock.UtcNow;
        var finalEntries = entries
            .Where(entry => entry.UserId != userId)
            .ToList();

        // 旧的活动账号属于另一个用户：保留它，换账号后仍可从 jar 切回。
        if (previous is not null && previous.UserId != userId && previous.Sid != newSid)
        {
            finalEntries.Add(new AccountJarCookie.Entry(previous.UserId, previous.Sid, now));
        }

        finalEntries.Add(new AccountJarCookie.Entry(userId, newSid, now));

        SessionCookie.Write(context, newSid, expiresAt);
        jar.Write(context, finalEntries, expiresAt);
    }
}
