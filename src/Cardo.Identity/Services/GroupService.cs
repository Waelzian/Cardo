using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>用户组的增删改查与成员维护。组本身不承载权限，阶段 2 用于角色分配。</summary>
public sealed class GroupService(
    IdpDbContext db,
    RoleService roles,
    PermissionSnapshotCache permissions,
    IClock clock)
{
    public static string Normalize(string name) => name.Trim().ToUpperInvariant();

    public async Task<IReadOnlyList<GroupInfo>> ListAsync(CancellationToken cancellationToken)
        => await db.UserGroups
            .AsNoTracking()
            .OrderBy(x => x.Name)
            .Select(x => new GroupInfo(x.Id, x.Name, x.Description, x.Members.Count, x.CreatedAt))
            .ToListAsync(cancellationToken);

    public Task<GroupInfo?> FindAsync(Guid id, CancellationToken cancellationToken)
        => db.UserGroups
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new GroupInfo(x.Id, x.Name, x.Description, x.Members.Count, x.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<GroupInfo> CreateAsync(
        string name,
        string? description,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var group = new UserGroup
        {
            Id = Guid.CreateVersion7(),
            Name = name.Trim(),
            NormalizedName = Normalize(name),
            Description = CleanDescription(description),
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.UserGroups.Add(group);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_group_name", "该组名已被使用。");
        }

        return new GroupInfo(group.Id, group.Name, group.Description, 0, group.CreatedAt);
    }

    public async Task<GroupInfo> UpdateAsync(
        Guid id,
        string name,
        string? description,
        CancellationToken cancellationToken)
    {
        var group = await db.UserGroups.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                    ?? throw BusinessErrorException.NotFound("用户组");

        group.Name = name.Trim();
        group.NormalizedName = Normalize(name);
        group.Description = CleanDescription(description);
        group.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_group_name", "该组名已被使用。");
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict("concurrency_conflict", "该组已被他人修改，请刷新后重试。");
        }

        var memberCount = await db.GroupMembers.CountAsync(x => x.GroupId == id, cancellationToken);
        return new GroupInfo(group.Id, group.Name, group.Description, memberCount, group.CreatedAt);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var group = await db.UserGroups.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                    ?? throw BusinessErrorException.NotFound("用户组");

        var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            await roles.AcquireAdminMutationLockAsync(cancellationToken);
            await roles.EnsureNotLastAdminAfterGroupRemovalAsync(id, cancellationToken);

            db.UserGroups.Remove(group);
            await db.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                permissions.InvalidateAll();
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

    public async Task<IReadOnlyList<GroupInfo>> ListForUserAsync(
        Guid userId,
        CancellationToken cancellationToken)
        => await db.GroupMembers
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.Group!.Name)
            .Select(x => new GroupInfo(
                x.Group!.Id,
                x.Group.Name,
                x.Group.Description,
                x.Group.Members.Count,
                x.Group.CreatedAt))
            .ToListAsync(cancellationToken);

    /// <summary>整体替换某个用户的组。未知组 id 直接报错，不做静默忽略。</summary>
    public async Task SetUserGroupsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> groupIds,
        CancellationToken cancellationToken)
    {
        var wanted = groupIds.Distinct().ToList();

        var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        try
        {
            await roles.AcquireAdminMutationLockAsync(cancellationToken);

            if (wanted.Count > 0)
            {
                var existingIds = await db.UserGroups
                    .Where(x => wanted.Contains(x.Id))
                    .Select(x => x.Id)
                    .ToListAsync(cancellationToken);

                if (existingIds.Count != wanted.Count)
                {
                    throw BusinessErrorException.Invalid("unknown_group", "包含不存在的用户组。");
                }
            }

            await roles.EnsureNotLastAdminAfterGroupChangeAsync(userId, wanted, cancellationToken);

            var current = await db.GroupMembers
                .Where(x => x.UserId == userId)
                .ToListAsync(cancellationToken);

            var toRemove = current.Where(x => !wanted.Contains(x.GroupId)).ToList();
            var currentIds = current.Select(x => x.GroupId).ToHashSet();
            var toAdd = wanted.Where(id => !currentIds.Contains(id));

            db.GroupMembers.RemoveRange(toRemove);

            var now = clock.UtcNow;
            foreach (var groupId in toAdd)
            {
                db.GroupMembers.Add(new GroupMember
                {
                    GroupId = groupId,
                    UserId = userId,
                    JoinedAt = now,
                });
            }

            await db.SaveChangesAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                permissions.InvalidateAll();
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

    public async Task<Dictionary<Guid, List<string>>> GroupNamesForUsersAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var rows = await db.GroupMembers
            .AsNoTracking()
            .Where(x => userIds.Contains(x.UserId))
            .Select(x => new { x.UserId, x.Group!.Name })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.Name).OrderBy(x => x).ToList());
    }

    private static string? CleanDescription(string? description)
        => string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}
