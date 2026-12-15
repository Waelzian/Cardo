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

        permissionCache.InvalidateAll();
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

        permissionCache.InvalidateAll();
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
        permissionCache.InvalidateAll();
        await WriteAuditAsync("rbac.role.deleted", actorId, actorName, id, null, cancellationToken);
    }
}
