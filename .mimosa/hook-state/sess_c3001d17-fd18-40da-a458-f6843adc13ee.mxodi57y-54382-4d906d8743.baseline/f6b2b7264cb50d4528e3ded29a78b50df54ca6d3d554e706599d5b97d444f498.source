using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cardo.Identity.Services;

/// <summary>
/// 平台角色与分配。权限取直接角色和组继承角色的并集；
/// 最后一个平台管理员的保护同时覆盖直接分配与组继承。
/// </summary>
public sealed class RoleService(IdpDbContext db, IdpAuditEventWriter audit, IClock clock)
{
    public const int NameMaxLength = 64;
    public const int DescriptionMaxLength = 256;

    // “CARDOADM”的 ASCII 十六进制，用作最后管理员检查的事务级 advisory lock。
    private const long AdminMutationLockKey = 0x4D4336303941444D;

    /// <summary>
    /// 串行化所有可能移除最后一个平台管理员的操作。调用方必须已经在事务中。
    /// </summary>
    public Task AcquireAdminMutationLockAsync(CancellationToken cancellationToken)
        => db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            new object[] { AdminMutationLockKey },
            cancellationToken);

    public static string Normalize(string name) => name.Trim().ToUpperInvariant();

    public static IReadOnlyList<PermissionInfo> Catalog { get; } =
    [
        new(CardoPermissions.PlatformAdmin, "平台", "平台超管", "拥有全部权限，仅内置平台管理员角色可用。"),
        new(CardoPermissions.PlatformRead, "平台", "查看平台概览", null),
        new(CardoPermissions.PlatformSettingsRead, "平台", "查看平台设置", null),
        new(CardoPermissions.PlatformSettingsWrite, "平台", "修改平台设置", null),
        new(CardoPermissions.UsersRead, "用户与组", "查看用户", null),
        new(CardoPermissions.UsersWrite, "用户与组", "管理用户", null),
        new(CardoPermissions.GroupsRead, "用户与组", "查看用户组", null),
        new(CardoPermissions.GroupsWrite, "用户与组", "管理用户组", null),
        new(CardoPermissions.SessionsRead, "用户与组", "查看会话", null),
        new(CardoPermissions.SessionsRevoke, "用户与组", "结束会话", null),
        new(CardoPermissions.ClientsRead, "应用与授权", "查看客户端", null),
        new(CardoPermissions.ClientsWrite, "应用与授权", "管理客户端", null),
        new(CardoPermissions.ResourcesRead, "应用与授权", "查看资源与 Scope", null),
        new(CardoPermissions.ResourcesWrite, "应用与授权", "管理资源与 Scope", null),
        new(CardoPermissions.RolesRead, "角色与密钥", "查看角色", null),
        new(CardoPermissions.RolesWrite, "角色与密钥", "管理角色", null),
        new(CardoPermissions.SigningKeysRead, "角色与密钥", "查看签名密钥", null),
        new(CardoPermissions.SigningKeysRotate, "角色与密钥", "轮换签名密钥", null),
        new(CardoPermissions.AuditRead, "角色与密钥", "查看审计", null),
        new(CardoPermissions.GatewayRead, "网关", "查看网关配置", "查看业务应用、路由、上游集群与目标实例。"),
        new(CardoPermissions.GatewayWrite, "网关", "管理网关配置", "新建、修改与删除业务应用、路由、上游集群与目标实例。"),
        new(CardoPermissions.GatewayPublish, "网关", "发布网关配置", "发布或回滚网关配置变更；仅编辑权限的角色无法发布。"),
        new(CardoPermissions.ServersRead, "服务器", "查看服务器", "查看服务器清单、指标、库存、文件与终端会话记录。"),
        new(CardoPermissions.ServersWrite, "服务器", "管理服务器", "注册、编辑、删除服务器，管理入网令牌与代理证书。"),
        new(CardoPermissions.ServersOperate, "服务器", "执行运维命令", "提交白名单内的服务与容器启停/重启命令。"),
        new(CardoPermissions.ServersTerminal, "服务器", "打开终端", "经 MFA 再认证后打开录制型 Web 终端。"),
        new(CardoPermissions.ServersFiles, "服务器", "传输文件", "在白名单根目录下浏览、上传、下载与管理文件。"),
        new(CardoPermissions.ServersApprove, "服务器", "审批运维命令", "批准或驳回其他管理员提交的高危运维命令。"),
    ];

    public async Task<IReadOnlyList<RoleInfo>> ListAsync(CancellationToken cancellationToken)
    {
        var roles = await db.Roles
            .AsNoTracking()
            .Include(x => x.Permissions)
            .OrderByDescending(x => x.IsBuiltin)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var counts = await GetAssignmentCountsAsync(cancellationToken);
        return roles.Select(x => ToInfo(x, counts)).ToList();
    }

    public async Task<RoleInfo> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var role = await db.Roles
                       .AsNoTracking()
                       .Include(x => x.Permissions)
                       .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("角色");

        var counts = await GetAssignmentCountsAsync(cancellationToken);
        return ToInfo(role, counts);
    }

    public async Task<RoleInfo> CreateAsync(
        string name,
        string? description,
        IReadOnlyCollection<string> permissions,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        ValidateName(name);
        var cleanPermissions = ValidatePermissions(permissions, allowAdmin: false);

        if (await db.Roles.AnyAsync(x => x.NormalizedName == Normalize(name), cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_role_name", "该角色名已被使用。");
        }

        var now = clock.UtcNow;
        var role = new Role
        {
            Id = Guid.CreateVersion7(),
            Name = name.Trim(),
            NormalizedName = Normalize(name),
            Description = CleanDescription(description),
            IsBuiltin = false,
            CreatedAt = now,
            UpdatedAt = now,
        };

        foreach (var permission in cleanPermissions)
        {
            role.Permissions.Add(new RolePermission { RoleId = role.Id, Permission = permission });
        }

        db.Roles.Add(role);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_role_name", "该角色名已被使用。");
        }

        await WriteAuditAsync("rbac.role.created", actorId, actorName, role.Id, null, cancellationToken);
        return await GetAsync(role.Id, cancellationToken);
    }

    public async Task<RoleInfo> UpdateAsync(
        Guid id,
        string name,
        string? description,
        IReadOnlyCollection<string> permissions,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var role = await db.Roles
                       .Include(x => x.Permissions)
                       .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("角色");

        if (role.IsBuiltin)
        {
            throw BusinessErrorException.Invalid("builtin_role", "内置角色不可修改。");
        }

        ValidateName(name);
        var cleanPermissions = ValidatePermissions(permissions, allowAdmin: false);

        if (!string.Equals(role.NormalizedName, Normalize(name), StringComparison.Ordinal)
            && await db.Roles.AnyAsync(x => x.NormalizedName == Normalize(name), cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_role_name", "该角色名已被使用。");
        }

        role.Name = name.Trim();
        role.NormalizedName = Normalize(name);
        role.Description = CleanDescription(description);
        role.UpdatedAt = clock.UtcNow;

        db.RolePermissions.RemoveRange(role.Permissions);
        role.Permissions.Clear();
        foreach (var permission in cleanPermissions)
        {
            role.Permissions.Add(new RolePermission { RoleId = role.Id, Permission = permission });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_role_name", "该角色名已被使用。");
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict("concurrency_conflict", "该角色已被他人修改，请刷新后重试。");
        }

        await WriteAuditAsync("rbac.role.updated", actorId, actorName, role.Id, null, cancellationToken);
        return await GetAsync(role.Id, cancellationToken);
    }

    public async Task DeleteAsync(
        Guid id,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var role = await db.Roles
                       .Include(x => x.Assignments)
                       .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("角色");

        if (role.IsBuiltin)
        {
            throw BusinessErrorException.Invalid("builtin_role", "内置角色不可删除。");
        }

        if (role.Assignments.Count > 0)
        {
            throw BusinessErrorException.Conflict("role_in_use", "该角色仍有用户或用户组分配，请先移除。");
        }

        db.Roles.Remove(role);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("rbac.role.deleted", actorId, actorName, id, null, cancellationToken);
    }

    public async Task<IReadOnlyList<RoleRef>> GetRolesForUserAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new RoleRef(x.Role!.Id, x.Role.Name, x.Role.IsBuiltin))
            .ToListAsync(cancellationToken);

        return rows.OrderBy(x => x.Name).ToList();
    }

    public async Task<IReadOnlyList<RoleRef>> GetRolesForGroupAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.GroupId == groupId)
            .Select(x => new RoleRef(x.Role!.Id, x.Role.Name, x.Role.IsBuiltin))
            .ToListAsync(cancellationToken);

        return rows.OrderBy(x => x.Name).ToList();
    }

    public async Task<Dictionary<Guid, List<RoleRef>>> GetRolesForUsersAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.UserId != null && userIds.Contains(x.UserId.Value))
            .Select(x => new { UserId = x.UserId!.Value, Role = new RoleRef(x.Role!.Id, x.Role.Name, x.Role.IsBuiltin) })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Role).OrderBy(x => x.Name).ToList());
    }

    public async Task<Dictionary<Guid, List<RoleRef>>> GetRolesForGroupsAsync(
        IReadOnlyCollection<Guid> groupIds,
        CancellationToken cancellationToken)
    {
        if (groupIds.Count == 0)
        {
            return [];
        }

        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.GroupId != null && groupIds.Contains(x.GroupId.Value))
            .Select(x => new { GroupId = x.GroupId!.Value, Role = new RoleRef(x.Role!.Id, x.Role.Name, x.Role.IsBuiltin) })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.GroupId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Role).OrderBy(x => x.Name).ToList());
    }

    /// <summary>整体替换用户的直接角色；组继承角色不受影响。</summary>
    public async Task SetUserRolesAsync(
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var transaction = await BeginAdminMutationAsync(cancellationToken);

        try
        {
            var user = await db.Users.FirstOrDefaultAsync(x => x.Id == userId, cancellationToken)
                       ?? throw BusinessErrorException.NotFound("用户");

            var wanted = await LoadRolesAsync(roleIds, cancellationToken);
            var adminRoleId = await GetBuiltinRoleIdAsync(CardoRoles.PlatformAdmin, cancellationToken);

            var (directAdmins, adminGroups) = await GetAdminStateAsync(cancellationToken);
            var proposedDirect = directAdmins.ToHashSet();
            if (wanted.Any(x => x.Id == adminRoleId))
            {
                proposedDirect.Add(userId);
            }
            else
            {
                proposedDirect.Remove(userId);
            }

            await EnsureActiveAdminRemainsAsync(proposedDirect, adminGroups, cancellationToken);

            var current = await db.RoleAssignments
                .Where(x => x.UserId == userId)
                .ToListAsync(cancellationToken);

            db.RoleAssignments.RemoveRange(current);

            var now = clock.UtcNow;
            foreach (var role in wanted)
            {
                db.RoleAssignments.Add(new RoleAssignment
                {
                    Id = Guid.CreateVersion7(),
                    RoleId = role.Id,
                    UserId = user.Id,
                    CreatedAt = now,
                });
            }

            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync(
                "rbac.assignment.user.updated",
                actorId,
                actorName,
                user.Id,
                $$"""{"roles":[{{string.Join(',', wanted.Select(x => $"\"{x.Name}\""))}}]}""",
                cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    /// <summary>整体替换用户组的角色。</summary>
    public async Task SetGroupRolesAsync(
        Guid groupId,
        IReadOnlyCollection<Guid> roleIds,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var transaction = await BeginAdminMutationAsync(cancellationToken);

        try
        {
            var group = await db.UserGroups.FirstOrDefaultAsync(x => x.Id == groupId, cancellationToken)
                        ?? throw BusinessErrorException.NotFound("用户组");

            var wanted = await LoadRolesAsync(roleIds, cancellationToken);
            var adminRoleId = await GetBuiltinRoleIdAsync(CardoRoles.PlatformAdmin, cancellationToken);

            var (directAdmins, adminGroups) = await GetAdminStateAsync(cancellationToken);
            var proposedGroups = adminGroups.ToHashSet();
            if (wanted.Any(x => x.Id == adminRoleId))
            {
                proposedGroups.Add(groupId);
            }
            else
            {
                proposedGroups.Remove(groupId);
            }

            await EnsureActiveAdminRemainsAsync(directAdmins, proposedGroups, cancellationToken);

            var current = await db.RoleAssignments
                .Where(x => x.GroupId == groupId)
                .ToListAsync(cancellationToken);

            db.RoleAssignments.RemoveRange(current);

            var now = clock.UtcNow;
            foreach (var role in wanted)
            {
                db.RoleAssignments.Add(new RoleAssignment
                {
                    Id = Guid.CreateVersion7(),
                    RoleId = role.Id,
                    GroupId = group.Id,
                    CreatedAt = now,
                });
            }

            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync(
                "rbac.assignment.group.updated",
                actorId,
                actorName,
                group.Id,
                $$"""{"roles":[{{string.Join(',', wanted.Select(x => $"\"{x.Name}\""))}}]}""",
                cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    /// <summary>停用或删除用户前的最后管理员检查。</summary>
    public async Task EnsureNotLastAdminAfterUserRemovalAsync(Guid userId, CancellationToken cancellationToken)
    {
        var (directAdmins, adminGroups) = await GetAdminStateAsync(cancellationToken);

        if (!directAdmins.Contains(userId) && !await IsMemberOfAnyAsync(userId, adminGroups, cancellationToken))
        {
            return;
        }

        directAdmins.Remove(userId);
        await EnsureActiveAdminRemainsAsync(directAdmins, adminGroups, cancellationToken, excludeUserId: userId);
    }

    /// <summary>删除用户组前的最后管理员检查。</summary>
    public async Task EnsureNotLastAdminAfterGroupRemovalAsync(Guid groupId, CancellationToken cancellationToken)
    {
        var (directAdmins, adminGroups) = await GetAdminStateAsync(cancellationToken);

        if (!adminGroups.Contains(groupId))
        {
            return;
        }

        adminGroups.Remove(groupId);
        await EnsureActiveAdminRemainsAsync(directAdmins, adminGroups, cancellationToken);
    }

    /// <summary>
    /// 用户组成员变更前的最后管理员检查。调用方必须持有 AdminMutationLock。
    /// </summary>
    public async Task EnsureNotLastAdminAfterGroupChangeAsync(
        Guid userId,
        IReadOnlyCollection<Guid> proposedGroupIds,
        CancellationToken cancellationToken)
    {
        var (directAdmins, adminGroups) = await GetAdminStateAsync(cancellationToken);
        if (directAdmins.Contains(userId) || adminGroups.Count == 0)
        {
            return;
        }

        if (!await IsMemberOfAnyAsync(userId, adminGroups, cancellationToken))
        {
            return;
        }

        if (proposedGroupIds.Any(adminGroups.Contains))
        {
            return;
        }

        await EnsureActiveAdminRemainsAsync(
            directAdmins,
            adminGroups,
            cancellationToken,
            excludeUserId: userId);
    }

    public async Task AssignBuiltinRoleAsync(Guid userId, string roleName, CancellationToken cancellationToken)
    {
        var roleId = await GetBuiltinRoleIdAsync(roleName, cancellationToken);

        if (await db.RoleAssignments.AnyAsync(
                x => x.UserId == userId && x.RoleId == roleId,
                cancellationToken))
        {
            return;
        }

        db.RoleAssignments.Add(new RoleAssignment
        {
            Id = Guid.CreateVersion7(),
            RoleId = roleId,
            UserId = userId,
            CreatedAt = clock.UtcNow,
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<IDbContextTransaction?> BeginAdminMutationAsync(CancellationToken cancellationToken)
    {
        var owned = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            await AcquireAdminMutationLockAsync(cancellationToken);
            return owned;
        }
        catch
        {
            if (owned is not null)
            {
                await owned.DisposeAsync();
            }

            throw;
        }
    }

    private async Task<IReadOnlyList<Role>> LoadRolesAsync(
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken)
    {
        var wanted = roleIds.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var roles = await db.Roles.Where(x => wanted.Contains(x.Id)).ToListAsync(cancellationToken);
        if (roles.Count != wanted.Count)
        {
            throw BusinessErrorException.Invalid("unknown_role", "包含不存在的角色。");
        }

        return roles;
    }

    private async Task<Guid> GetBuiltinRoleIdAsync(string roleName, CancellationToken cancellationToken)
    {
        var normalized = Normalize(roleName);
        var id = await db.Roles
            .AsNoTracking()
            .Where(x => x.NormalizedName == normalized && x.IsBuiltin)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return id ?? throw new InvalidOperationException($"内置角色 {roleName} 未初始化。");
    }

    private async Task<(HashSet<Guid> DirectAdmins, HashSet<Guid> AdminGroups)> GetAdminStateAsync(
        CancellationToken cancellationToken)
    {
        var roleId = await GetBuiltinRoleIdAsync(CardoRoles.PlatformAdmin, cancellationToken);

        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.RoleId == roleId)
            .Select(x => new { x.UserId, x.GroupId })
            .ToListAsync(cancellationToken);

        return (
            rows.Where(x => x.UserId != null).Select(x => x.UserId!.Value).ToHashSet(),
            rows.Where(x => x.GroupId != null).Select(x => x.GroupId!.Value).ToHashSet());
    }

    private async Task EnsureActiveAdminRemainsAsync(
        IReadOnlySet<Guid> directAdmins,
        IReadOnlySet<Guid> adminGroups,
        CancellationToken cancellationToken,
        Guid? excludeUserId = null)
    {
        var candidates = directAdmins.ToHashSet();

        if (adminGroups.Count > 0)
        {
            var groupMembers = await db.GroupMembers
                .AsNoTracking()
                .Where(x => adminGroups.Contains(x.GroupId))
                .Select(x => x.UserId)
                .Distinct()
                .ToListAsync(cancellationToken);

            candidates.UnionWith(groupMembers);
        }

        if (excludeUserId is not null)
        {
            candidates.Remove(excludeUserId.Value);
        }

        if (candidates.Count == 0)
        {
            throw BusinessErrorException.Conflict("last_admin", "不能移除最后一个启用的平台管理员。");
        }

        var activeCount = await db.Users.CountAsync(
            x => candidates.Contains(x.Id) && x.Status == UserStatuses.Active,
            cancellationToken);

        if (activeCount == 0)
        {
            throw BusinessErrorException.Conflict("last_admin", "不能移除最后一个启用的平台管理员。");
        }
    }

    private Task<bool> IsMemberOfAnyAsync(
        Guid userId,
        IReadOnlySet<Guid> groupIds,
        CancellationToken cancellationToken)
        => groupIds.Count == 0
            ? Task.FromResult(false)
            : db.GroupMembers.AnyAsync(
                x => x.UserId == userId && groupIds.Contains(x.GroupId),
                cancellationToken);

    private async Task<Dictionary<Guid, (int Users, int Groups)>> GetAssignmentCountsAsync(
        CancellationToken cancellationToken)
    {
        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Select(x => new { x.RoleId, x.UserId, x.GroupId })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.RoleId)
            .ToDictionary(
                g => g.Key,
                g => (g.Count(x => x.UserId != null), g.Count(x => x.GroupId != null)));
    }

    private static RoleInfo ToInfo(Role role, Dictionary<Guid, (int Users, int Groups)> counts)
        => new(
            role.Id,
            role.Name,
            role.Description,
            role.IsBuiltin,
            role.Permissions.Select(x => x.Permission).OrderBy(x => x).ToList(),
            counts.TryGetValue(role.Id, out var count) ? count.Users : 0,
            counts.TryGetValue(role.Id, out var count2) ? count2.Groups : 0,
            role.CreatedAt);

    private static void ValidateName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length is < 2 or > NameMaxLength)
        {
            throw BusinessErrorException.Invalid("invalid_role_name", $"角色名长度需在 2 到 {NameMaxLength} 个字符之间。");
        }

        foreach (var ch in trimmed)
        {
            if (!char.IsLetterOrDigit(ch) && ch is not ('.' or '_' or '-'))
            {
                throw BusinessErrorException.Invalid("invalid_role_name", "角色名只能包含字母、数字、点、下划线和连字符。");
            }
        }
    }

    private static IReadOnlyList<string> ValidatePermissions(
        IReadOnlyCollection<string> permissions,
        bool allowAdmin)
    {
        var cleaned = permissions.Distinct(StringComparer.Ordinal).ToList();

        foreach (var permission in cleaned)
        {
            if (!CardoPermissions.IsKnown(permission))
            {
                throw BusinessErrorException.Invalid("unknown_permission", $"未知权限：{permission}。");
            }

            if (!allowAdmin && permission == CardoPermissions.PlatformAdmin)
            {
                throw BusinessErrorException.Invalid("invalid_permission", "自定义角色不能包含平台超管权限。");
            }
        }

        return cleaned;
    }

    private static string? CleanDescription(string? description)
        => string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private Task WriteAuditAsync(
        string action,
        Guid actorId,
        string? actorName,
        Guid targetId,
        string? detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actorId,
            actorName,
            "role",
            targetId.ToString(),
            detail,
            null,
            cancellationToken);
}
