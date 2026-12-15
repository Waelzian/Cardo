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
    public async Task<UserDetail> UpdateAsync(
        Guid id,
        UpdateUserInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        var mfaRequired = await mfaGuard.NormalizeAsync(input.MfaRequired, cancellationToken);

        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        var emailChanged = !string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase);

        if (email is not null && !string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            if (await users.EmailExistsAsync(email, cancellationToken))
            {
                throw BusinessErrorException.Conflict("duplicate_email", "该邮箱已被使用。");
            }

            user.Email = email;
            user.NormalizedEmail = UserService.Normalize(email);
        }
        else if (email is null)
        {
            user.Email = null;
            user.NormalizedEmail = null;
        }

        user.DisplayName = string.IsNullOrWhiteSpace(input.DisplayName) ? user.UserName : input.DisplayName.Trim();

        var mfaRequiredChanged = user.MfaRequired != mfaRequired;
        user.MfaRequired = mfaRequired;

        var now = clock.UtcNow;
        if (emailChanged)
        {
            user.EmailVerifiedAt = null;
        }

        user.UpdatedAt = now;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await roles.AcquireAdminMutationLockAsync(cancellationToken);

        if (emailChanged)
        {
            var pendingTokens = await db.OneTimeTokens
                .Where(x => x.UserId == user.Id
                            && x.Kind == OneTimeTokenKinds.EmailVerify
                            && x.UsedAt == null)
                .ToListAsync(cancellationToken);

            foreach (var token in pendingTokens)
            {
                token.UsedAt = now;
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_email", "该邮箱已被使用。");
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict("concurrency_conflict", "该用户已被他人修改，请刷新后重试。");
        }

        await groups.SetUserGroupsAsync(user.Id, input.GroupIds, cancellationToken);
        await roles.SetUserRolesAsync(user.Id, input.RoleIds, actorId, actorName, cancellationToken);

        if (mfaRequiredChanged)
        {
            // 用户级 MFA 要求变化后，旧会话与令牌不再代表新的安全要求。
            await sessions.RevokeAllAsync(user.Id, null, cancellationToken, CurrentTransaction(transaction));
            await revocations.RevokeByUserAsync(
                user.Id,
                cancellationToken,
                CurrentTransaction(transaction));
        }

        await transaction.CommitAsync(cancellationToken);
        permissions.InvalidateAll();

        await audit.WriteAsync(
            "user.updated",
            actorId,
            actorName,
            "user",
            user.Id.ToString(),
            null,
            null,
            cancellationToken);

        return await detailBuilder.BuildAsync(user, cancellationToken);
    }

    /// <summary>
    /// 启用或停用。停用会撤销该用户的全部会话，与状态写入在同一事务内完成。
    /// </summary>
    public async Task<UserDetail> SetStatusAsync(
        Guid id,
        string status,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        if (status is not (UserStatuses.Active or UserStatuses.Disabled))
        {
            throw BusinessErrorException.Invalid("invalid_status", "状态只能是启用或停用。");
        }

        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        if (status == UserStatuses.Disabled && user.Id == actorId)
        {
            throw BusinessErrorException.Invalid("cannot_disable_self", "不能停用自己的账号。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await roles.AcquireAdminMutationLockAsync(cancellationToken);

        if (status == UserStatuses.Disabled)
        {
            await roles.EnsureNotLastAdminAfterUserRemovalAsync(user.Id, cancellationToken);
        }

        user.Status = status;
        user.UpdatedAt = clock.UtcNow;

        if (status == UserStatuses.Active)
        {
            user.FailedLoginCount = 0;
            user.LockedUntil = null;
            user.ActivatedAt ??= clock.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);

        if (status == UserStatuses.Disabled)
        {
            await sessions.RevokeAllAsync(user.Id, null, cancellationToken, CurrentTransaction(transaction));
            await revocations.RevokeByUserAsync(
                user.Id,
                cancellationToken,
                CurrentTransaction(transaction));
        }

        await transaction.CommitAsync(cancellationToken);
        permissions.InvalidateUser(user.Id);

        await audit.WriteAsync(
            status == UserStatuses.Disabled ? "user.disabled" : "user.enabled",
            actorId,
            actorName,
            "user",
            user.Id.ToString(),
            null,
            null,
            cancellationToken);

        return await detailBuilder.BuildAsync(user, cancellationToken);
    }
}
