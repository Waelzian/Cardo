using Mc609.IdP.Security;
using Mc609.IdP.Stores;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace Mc609.IdP.Services;

/// <summary>
/// 交互登录成功后的会话轮换：撤销当前浏览器旧 sid 及其派生令牌，
/// 保留该用户在其他设备上的会话。只处理 Cookie 指向的那一个 sid。
/// </summary>
public sealed class SessionRotationService(
    SessionStore sessions,
    TokenRevocationStore revocations,
    NpgsqlDataSource dataSource)
{
    public async Task RevokePreviousAsync(
        HttpContext context,
        Guid newSid,
        CancellationToken cancellationToken)
    {
        var previousSid = SessionCookie.Read(context);
        if (previousSid is null || previousSid == newSid)
        {
            return;
        }

        var previous = await sessions.FindNotRevokedAsync(previousSid.Value, cancellationToken);
        if (previous is null)
        {
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await sessions.RevokeAsync(previousSid.Value, previous.UserId, cancellationToken, transaction);
        await revocations.RevokeBySessionForRotationAsync(previousSid.Value, cancellationToken, transaction);

        await transaction.CommitAsync(cancellationToken);
    }
}
