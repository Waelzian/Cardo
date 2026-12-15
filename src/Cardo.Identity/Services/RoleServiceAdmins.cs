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

public sealed partial class RoleService
{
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
        permissionCache.InvalidateAll();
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
}
