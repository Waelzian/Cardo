using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>用户列表与详情查询。写入操作在 <see cref="UserAdminService"/>。</summary>
public sealed class UserQueryService(
    CardoDbContext db,
    RoleService roles,
    UserDetailBuilder detailBuilder)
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

        var rows = await query
            .OrderBy(x => x.UserName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new UserRow(
                x.Id,
                x.UserName,
                x.DisplayName,
                x.Email,
                x.Status,
                x.MfaRequired,
                db.Credentials.Any(c => c.UserId == x.Id && c.Type == CredentialTypes.Totp),
                db.Passkeys.Count(p => p.UserId == x.Id),
                x.CreatedAt,
                x.LastLoginAt))
            .ToListAsync(cancellationToken);

        var rolesByUser = await roles.GetRolesForUsersAsync(
            rows.Select(x => x.Id).ToList(),
            cancellationToken);

        var items = rows
            .Select(x =>
            {
                var userRoles = rolesByUser.TryGetValue(x.Id, out var value) ? value : [];
                return new UserSummary(
                    x.Id,
                    x.UserName,
                    x.DisplayName,
                    x.Email,
                    x.Status,
                    userRoles.Any(r => r.Name == CardoRoles.PlatformAdmin),
                    userRoles,
                    x.MfaRequired,
                    x.HasTotp,
                    x.PasskeyCount,
                    x.CreatedAt,
                    x.LastLoginAt);
            })
            .ToList();

        return new UserListResult(items, total);
    }

    public async Task<UserDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.Users
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("用户");

        return await detailBuilder.BuildAsync(user, cancellationToken);
    }

    private sealed record UserRow(
        Guid Id,
        string UserName,
        string DisplayName,
        string? Email,
        string Status,
        bool? MfaRequired,
        bool HasTotp,
        int PasskeyCount,
        DateTimeOffset CreatedAt,
        DateTimeOffset? LastLoginAt);
}
