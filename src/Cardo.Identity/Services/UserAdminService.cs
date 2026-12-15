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
public sealed partial class UserAdminService
{
    private readonly IdpDbContext db;
    private readonly UserService users;
    private readonly GroupService groups;
    private readonly RoleService roles;
    private readonly UserDetailBuilder detailBuilder;
    private readonly InvitationService invitations;
    private readonly MfaRequirementGuard mfaGuard;
    private readonly MfaImpactService mfaImpact;
    private readonly SessionStore sessions;
    private readonly TokenRevocationStore revocations;
    private readonly IdpSettingsStore settingsStore;
    private readonly IdpAuditEventWriter audit;
    private readonly PermissionSnapshotCache permissions;
    private readonly IClock clock;

    public UserAdminService(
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
        PermissionSnapshotCache permissions,
        IClock clock)
    {
        this.db = db;
        this.users = users;
        this.groups = groups;
        this.roles = roles;
        this.detailBuilder = detailBuilder;
        this.invitations = invitations;
        this.mfaGuard = mfaGuard;
        this.mfaImpact = mfaImpact;
        this.sessions = sessions;
        this.revocations = revocations;
        this.settingsStore = settingsStore;
        this.audit = audit;
        this.permissions = permissions;
        this.clock = clock;
    }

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
        permissions.InvalidateAll();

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
