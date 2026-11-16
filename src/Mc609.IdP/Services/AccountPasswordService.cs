using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Security;
using Mc609.IdP.Stores;
using Mc609.Platform;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Mc609.IdP.Services;

/// <summary>
/// 用户自助修改密码。策略要求结束其他会话时，同时撤销那些会话名下的令牌。
/// </summary>
public sealed class AccountPasswordService(
    Mc609DbContext db,
    UserService users,
    Argon2PasswordHasher hasher,
    PlatformSettingsStore settingsStore,
    SessionStore sessions,
    TokenRevocationStore revocations,
    AuditLogWriter audit,
    IClock clock)
{
    /// <summary>返回被结束的其他会话数量。</summary>
    public async Task<int> ChangeAsync(
        User user,
        Guid currentSid,
        string currentPassword,
        string newPassword,
        string? ip,
        CancellationToken cancellationToken)
    {
        var verification = await users.VerifyPasswordAsync(user, currentPassword, cancellationToken);
        if (verification == PasswordVerificationResult.Failed)
        {
            throw BusinessErrorException.Invalid("invalid_password", "当前密码不正确。");
        }

        var security = (await settingsStore.GetAsync(cancellationToken)).Security;
        var policyError = PasswordPolicy.Validate(newPassword, security.Password);
        if (policyError is not null)
        {
            throw BusinessErrorException.Invalid("weak_password", policyError);
        }

        if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("password_unchanged", "新密码不能与当前密码相同。");
        }

        var credential = await db.Credentials.FirstOrDefaultAsync(
            x => x.UserId == user.Id && x.Type == CredentialTypes.Password,
            cancellationToken) ?? throw BusinessErrorException.Invalid("invalid_password", "当前密码不正确。");

        var now = clock.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        credential.Secret = hasher.Hash(newPassword);
        credential.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        var revoked = 0;
        if (security.Password.RevokeOtherSessions)
        {
            var active = await sessions.ListActiveAsync(user.Id, cancellationToken);
            var others = active.Where(x => x.Sid != currentSid).Select(x => x.Sid).ToList();

            if (others.Count > 0)
            {
                var dbTransaction = (NpgsqlTransaction)transaction.GetDbTransaction();
                await sessions.RevokeAllAsync(user.Id, currentSid, cancellationToken, dbTransaction);

                foreach (var sid in others)
                {
                    await revocations.RevokeBySessionAsync(sid, cancellationToken, dbTransaction);
                }
            }

            revoked = others.Count;
        }

        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "account.password.changed",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            $"{{\"revokedSessions\":{revoked}}}",
            ip,
            cancellationToken);

        return revoked;
    }
}
