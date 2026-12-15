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
                permissionCache.InvalidateAll();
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
                permissionCache.InvalidateAll();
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
}
