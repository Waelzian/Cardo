using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Stores;
using Mc609.Platform;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Mc609.IdP.Services;

/// <summary>
/// 管理面的用户操作。跨 EF 与 Dapper 的写操作按《数据访问约定》第 5 节，
/// 在同一个 EF 事务里取同一个连接的 NpgsqlTransaction 顺序执行。
/// </summary>
public sealed class UserAdminService(
    Mc609DbContext db,
    UserService users,
    GroupService groups,
    InvitationService invitations,
    OneTimeTokenStore tokens,
    SessionStore sessions,
    AuditLogWriter audit,
    IClock clock)
{
    public async Task<UserListResult> ListAsync(
        string? search,
        string? status,
        Guid? groupId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(x =>
                EF.Functions.ILike(x.UserName, term)
                || (x.Email != null && EF.Functions.ILike(x.Email, term))
                || EF.Functions.ILike(x.DisplayName, term));
        }

        if (!string.IsNullOrWhiteSpace(status) && UserStatuses.IsValid(status))
        {
            query = query.Where(x => x.Status == status);
        }

        if (groupId is not null)
        {
            query = query.Where(x => x.GroupMembers.Any(m => m.GroupId == groupId));
        }

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(x => x.UserName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new UserSummary(
                x.Id,
                x.UserName,
                x.DisplayName,
                x.Email,
                x.Status,
                x.IsPlatformAdmin,
                x.MfaRequired,
                db.Credentials.Any(c => c.UserId == x.Id && c.Type == CredentialTypes.Totp),
                db.Passkeys.Count(p => p.UserId == x.Id),
                x.CreatedAt,
                x.LastLoginAt))
            .ToListAsync(cancellationToken);

        return new UserListResult(items, total);
    }

    public async Task<UserDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.Users
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        return await BuildDetailAsync(user, cancellationToken);
    }

    public async Task<CreateUserResult> CreateAsync(
        CreateUserInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        if (await users.UserNameExistsAsync(input.UserName, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_user_name", "该登录名已被使用。");
        }

        if (!string.IsNullOrWhiteSpace(input.Email)
            && await users.EmailExistsAsync(input.Email, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_email", "该邮箱已被使用。");
        }

        var user = await users.CreatePendingAsync(
            input.UserName,
            input.Email,
            input.DisplayName ?? string.Empty,
            password: null,
            cancellationToken);

        user.IsPlatformAdmin = input.IsPlatformAdmin;
        user.MfaRequired = input.MfaRequired;
        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        if (input.GroupIds.Count > 0)
        {
            await groups.SetUserGroupsAsync(user.Id, input.GroupIds, cancellationToken);
        }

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

        return new CreateUserResult(await BuildDetailAsync(user, cancellationToken), invitation);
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

        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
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

        if (user.IsPlatformAdmin && !input.IsPlatformAdmin)
        {
            await EnsureNotLastAdminAsync(user.Id, cancellationToken);
        }

        user.DisplayName = string.IsNullOrWhiteSpace(input.DisplayName) ? user.UserName : input.DisplayName.Trim();
        user.IsPlatformAdmin = input.IsPlatformAdmin;
        user.MfaRequired = input.MfaRequired;
        user.UpdatedAt = clock.UtcNow;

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

        await audit.WriteAsync(
            "user.updated",
            actorId,
            actorName,
            "user",
            user.Id.ToString(),
            null,
            null,
            cancellationToken);

        return await BuildDetailAsync(user, cancellationToken);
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

        if (status == UserStatuses.Disabled)
        {
            if (user.Id == actorId)
            {
                throw BusinessErrorException.Invalid("cannot_disable_self", "不能停用自己的账号。");
            }

            if (user.IsPlatformAdmin)
            {
                await EnsureNotLastAdminAsync(user.Id, cancellationToken);
            }
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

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

        return await BuildDetailAsync(user, cancellationToken);
    }

    /// <summary>
    /// 永久删除。凭据、Passkey、组成员、令牌随外键级联清理，会话先显式撤销再随用户删除。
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

        if (user.IsPlatformAdmin)
        {
            await EnsureNotLastAdminAsync(user.Id, cancellationToken);
        }

        var userName = user.UserName;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await sessions.RevokeAllAsync(user.Id, null, cancellationToken, CurrentTransaction(transaction));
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

    /// <summary>重置 MFA：清除 TOTP 与全部 Passkey，并撤销该用户所有会话。</summary>
    public async Task<UserDetail> ResetMfaAsync(
        Guid id,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var totp = await db.Credentials
            .Where(x => x.UserId == id && x.Type == CredentialTypes.Totp)
            .ToListAsync(cancellationToken);
        db.Credentials.RemoveRange(totp);

        var passkeys = await db.Passkeys.Where(x => x.UserId == id).ToListAsync(cancellationToken);
        db.Passkeys.RemoveRange(passkeys);

        user.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await sessions.RevokeAllAsync(user.Id, null, cancellationToken, CurrentTransaction(transaction));
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "user.mfa.reset",
            actorId,
            actorName,
            "user",
            user.Id.ToString(),
            $$"""{"totpRemoved":{{totp.Count}},"passkeysRemoved":{{passkeys.Count}}}""",
            null,
            cancellationToken);

        return await BuildDetailAsync(user, cancellationToken);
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

        return await BuildDetailAsync(user, cancellationToken);
    }

    private async Task<UserDetail> BuildDetailAsync(User user, CancellationToken cancellationToken)
    {
        var userGroups = await groups.ListForUserAsync(user.Id, cancellationToken);
        var hasTotp = await users.HasTotpAsync(user.Id, cancellationToken);
        var passkeys = await db.Passkeys.CountAsync(x => x.UserId == user.Id, cancellationToken);

        var invitationExpiresAt = user.Status == UserStatuses.Pending
            ? await tokens.GetPendingExpiryAsync(user.Id, OneTimeTokenKinds.Invite, cancellationToken)
            : null;

        return new UserDetail(
            user,
            userGroups,
            hasTotp,
            passkeys,
            invitationExpiresAt,
            user.LockedUntil is { } locked && locked > clock.UtcNow);
    }

    private async Task EnsureNotLastAdminAsync(Guid excludeUserId, CancellationToken cancellationToken)
    {
        var otherAdmins = await db.Users.CountAsync(
            x => x.IsPlatformAdmin && x.Status == UserStatuses.Active && x.Id != excludeUserId,
            cancellationToken);

        if (otherAdmins == 0)
        {
            throw BusinessErrorException.Conflict("last_admin", "不能移除最后一个启用的平台管理员。");
        }
    }

    private static Npgsql.NpgsqlTransaction CurrentTransaction(IDbContextTransaction transaction)
        => (Npgsql.NpgsqlTransaction)transaction.GetDbTransaction();
}
