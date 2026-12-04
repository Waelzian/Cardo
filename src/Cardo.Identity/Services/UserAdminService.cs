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

/// <summary>
/// 管理面的用户写操作。跨 EF 与 Dapper 的写操作按《数据访问约定》第 5 节，
/// 在同一个 EF 事务里取同一个连接的 NpgsqlTransaction 顺序执行。
/// </summary>
public sealed class UserAdminService(
    IdpDbContext db,
    UserService users,
    GroupService groups,
    RoleService roles,
    UserDetailBuilder detailBuilder,
    InvitationService invitations,
    MfaRequirementGuard mfaGuard,
    MfaImpactService mfaImpact,
    SessionStore sessions,
    TokenRevocationStore revocations,
    IdpSettingsStore settingsStore,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public async Task<CreateUserResult> CreateAsync(
        CreateUserInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var mfaRequired = await mfaGuard.NormalizeAsync(input.MfaRequired, cancellationToken);

        if (await users.UserNameExistsAsync(input.UserName, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_user_name", "该登录名已被使用。");
        }

        if (!string.IsNullOrWhiteSpace(input.Email)
            && await users.EmailExistsAsync(input.Email, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_email", "该邮箱已被使用。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = await users.CreatePendingAsync(
            input.UserName,
            input.Email,
            input.DisplayName ?? string.Empty,
            password: null,
            cancellationToken);

        user.MfaRequired = mfaRequired;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        if (input.GroupIds.Count > 0)
        {
            await groups.SetUserGroupsAsync(user.Id, input.GroupIds, cancellationToken);
        }

        await roles.SetUserRolesAsync(
            user.Id,
            input.RoleIds,
            actorId,
            actorName,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var invitation = await invitations.IssueAsync(user, actorId, input.SendInvitation, cancellationToken);

        await audit.WriteAsync(
            "user.created",
            actorId,
            actorName,
            "user",
            user.Id.ToString(),
            null,
            null,
            cancellationToken);

        return new CreateUserResult(await detailBuilder.BuildAsync(user, cancellationToken), invitation);
    }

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

    public async Task<InvitationResult> ResendInvitationAsync(
        Guid id,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        return await invitations.ResendAsync(user, actorId, cancellationToken);
    }

    public async Task<UserDetail> SetGroupsAsync(
        Guid id,
        IReadOnlyCollection<Guid> groupIds,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        await groups.SetUserGroupsAsync(user.Id, groupIds, cancellationToken);

        await audit.WriteAsync(
            "user.groups.updated",
            actorId,
            actorName,
            "user",
            user.Id.ToString(),
            $$"""{"groupCount":{{groupIds.Count}}}""",
            null,
            cancellationToken);

        return await detailBuilder.BuildAsync(user, cancellationToken);
    }

    public async Task<UserDetail> SetRolesAsync(
        Guid id,
        IReadOnlyCollection<Guid> roleIds,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        await roles.SetUserRolesAsync(user.Id, roleIds, actorId, actorName, cancellationToken);

        return await detailBuilder.BuildAsync(user, cancellationToken);
    }

    private static NpgsqlTransaction CurrentTransaction(IDbContextTransaction transaction)
        => (NpgsqlTransaction)transaction.GetDbTransaction();
}
