using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>
/// 读取用户的有效权限。权限来源是直接分配的角色与用户组继承的角色，按并集计算。
/// </summary>
public sealed class PermissionService(CardoDbContext db)
{
    public async Task<PermissionsSnapshot> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var roleIds = await GetEffectiveRoleIdsAsync(userId, cancellationToken);

        if (roleIds.Count == 0)
        {
            return new PermissionsSnapshot([], [], false);
        }

        var roles = await db.Roles
            .AsNoTracking()
            .Where(x => roleIds.Contains(x.Id))
            .OrderBy(x => x.Name)
            .Select(x => x.Name)
            .ToListAsync(cancellationToken);

        var permissions = await db.RolePermissions
            .AsNoTracking()
            .Where(x => roleIds.Contains(x.RoleId))
            .Select(x => x.Permission)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync(cancellationToken);

        return new PermissionsSnapshot(
            permissions,
            roles,
            permissions.Contains(CardoPermissions.PlatformAdmin, StringComparer.Ordinal));
    }

    public async Task<IReadOnlyList<Guid>> GetEffectiveRoleIdsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var directRoleIds = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => x.RoleId)
            .ToListAsync(cancellationToken);

        var groupRoleIds = await (
            from assignment in db.RoleAssignments.AsNoTracking()
            join membership in db.GroupMembers.AsNoTracking()
                on assignment.GroupId equals membership.GroupId
            where membership.UserId == userId
            select assignment.RoleId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return directRoleIds.Concat(groupRoleIds).Distinct().ToList();
    }
}
