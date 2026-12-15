using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cardo.Identity.Services;

public sealed partial class UserAdminService
{
    /// <summary>
    /// 永久删除。凭据、Passkey、组成员、角色分配随外键级联清理，会话先显式撤销再随用户删除。
    /// 审计记录保留。
    /// </summary>
    public async Task DeleteAsync(
        Guid id,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        if (id == actorId)
        {
            throw BusinessErrorException.Invalid("cannot_delete_self", "不能删除自己的账号。");
        }

        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await roles.AcquireAdminMutationLockAsync(cancellationToken);
        await roles.EnsureNotLastAdminAfterUserRemovalAsync(user.Id, cancellationToken);

        var userName = user.UserName;

        await sessions.RevokeAllAsync(user.Id, null, cancellationToken, CurrentTransaction(transaction));
        await revocations.RevokeByUserAsync(
            user.Id,
            cancellationToken,
            CurrentTransaction(transaction));
        db.Users.Remove(user);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        permissions.InvalidateUser(id);

        await audit.WriteAsync(
            "user.deleted",
            actorId,
            actorName,
            "user",
            id.ToString(),
            $$"""{"userName":"{{System.Text.Json.JsonEncodedText.Encode(userName)}}"}""",
            null,
            cancellationToken);
    }

    /// <summary>重置 MFA：清除 TOTP、全部 Passkey 与恢复码，并撤销该用户所有会话。</summary>
    public async Task<UserDetail> ResetMfaAsync(
        Guid id,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        var settings = (await settingsStore.GetAsync(cancellationToken)).Security.Mfa;
        await mfaImpact.EnsureResetSafeAsync(
            user,
            settings,
            actorId,
            actorName,
            ip: null,
            cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var totp = await db.Credentials
            .Where(x => x.UserId == id && x.Type == CredentialTypes.Totp)
            .ToListAsync(cancellationToken);
        db.Credentials.RemoveRange(totp);

        var passkeys = await db.Passkeys.Where(x => x.UserId == id).ToListAsync(cancellationToken);
        db.Passkeys.RemoveRange(passkeys);

        var codes = await db.MfaRecoveryCodes.Where(x => x.UserId == id).ToListAsync(cancellationToken);
        db.MfaRecoveryCodes.RemoveRange(codes);

        user.MfaFailedCount = 0;
        user.MfaLockedUntil = null;
        if (settings.Policy != MfaPolicies.Disabled)
        {
            // 重置后强制用户重新绑定，不能因为 optional 无因子而直接放行。
            user.MfaRequired = true;
        }

        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await sessions.RevokeAllAsync(user.Id, null, cancellationToken, CurrentTransaction(transaction));
        await revocations.RevokeByUserAsync(
            user.Id,
            cancellationToken,
            CurrentTransaction(transaction));
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "user.mfa.reset",
            actorId,
            actorName,
            "user",
            user.Id.ToString(),
            $$"""{"totpRemoved":{{totp.Count}},"passkeysRemoved":{{passkeys.Count}},"recoveryCodesRemoved":{{codes.Count}}}""",
            null,
            cancellationToken);

        return await detailBuilder.BuildAsync(user, cancellationToken);
    }
}
