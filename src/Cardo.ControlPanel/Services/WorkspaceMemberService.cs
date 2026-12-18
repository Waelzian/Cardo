using System.Security.Claims;
using System.Text.Json;
using Cardo.ControlPanel.Contracts;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ControlPanel.Services;

/// <summary>环境成员授权管理：允许平台超管或环境管理员维护本环境的成员角色。</summary>
public sealed class WorkspaceMemberService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<EnvironmentMemberSummary>> ListMembersAsync(
        Guid environmentId,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await EnsureCanManageMembersAsync(principal, environmentId, cancellationToken);

        var items = await db.EnvironmentMemberships
            .AsNoTracking()
            .Where(x => x.EnvironmentId == environmentId)
            .OrderBy(x => x.Role)
            .ThenBy(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        return items.Select(ToSummary).ToList();
    }

    public async Task<EnvironmentMemberSummary> UpsertMemberAsync(
        Guid environmentId,
        UpsertEnvironmentMemberRequest request,
        ClaimsPrincipal principal,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        await EnsureCanManageMembersAsync(principal, environmentId, cancellationToken);
        var role = NormalizeRole(request.Role);
        var now = clock.UtcNow;

        var existing = await db.EnvironmentMemberships
            .FirstOrDefaultAsync(
                x => x.EnvironmentId == environmentId && x.UserId == request.UserId,
                cancellationToken);

        if (existing is null)
        {
            existing = new EnvironmentMembership
            {
                Id = Guid.NewGuid(),
                EnvironmentId = environmentId,
                UserId = request.UserId,
                Role = role,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.EnvironmentMemberships.Add(existing);
        }
        else
        {
            existing.Role = role;
            existing.UpdatedAtUtc = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "workspace.member.upsert",
            actorId,
            actorName,
            "environment",
            environmentId.ToString(),
            JsonSerializer.Serialize(new { request.UserId, role }),
            ip,
            cancellationToken);

        return ToSummary(existing);
    }

    public async Task RemoveMemberAsync(
        Guid environmentId,
        Guid userId,
        ClaimsPrincipal principal,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        await EnsureCanManageMembersAsync(principal, environmentId, cancellationToken);

        var existing = await db.EnvironmentMemberships
            .FirstOrDefaultAsync(
                x => x.EnvironmentId == environmentId && x.UserId == userId,
                cancellationToken)
            ?? throw BusinessErrorException.NotFound("成员绑定");

        db.EnvironmentMemberships.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "workspace.member.remove",
            actorId,
            actorName,
            "environment",
            environmentId.ToString(),
            JsonSerializer.Serialize(new { userId }),
            ip,
            cancellationToken);
    }

    public static Dictionary<string, string[]> ValidateUpsert(UpsertEnvironmentMemberRequest request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (request.UserId == Guid.Empty)
        {
            errors["userId"] = ["请选择有效用户。"];
        }

        var role = NormalizeRole(request.Role ?? string.Empty);
        if (!EnvironmentRoles.All.Contains(role, StringComparer.Ordinal))
        {
            errors["role"] = ["角色仅支持 admin、operator 或 viewer。"];
        }

        return errors;
    }

    private async Task EnsureCanManageMembersAsync(
        ClaimsPrincipal principal,
        Guid environmentId,
        CancellationToken cancellationToken)
    {
        if (!await db.Environments.AnyAsync(x => x.Id == environmentId, cancellationToken))
        {
            throw BusinessErrorException.NotFound("环境");
        }

        if (principal.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin))
        {
            return;
        }

        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        if (!Guid.TryParse(raw, out var userId))
        {
            throw BusinessErrorException.Forbidden("environment_admin_required", "需要平台管理员或环境管理员权限。");
        }

        var isEnvAdmin = await db.EnvironmentMemberships
            .AsNoTracking()
            .AnyAsync(
                x => x.EnvironmentId == environmentId && x.UserId == userId && x.Role == EnvironmentRoles.Admin,
                cancellationToken);

        if (!isEnvAdmin)
        {
            throw BusinessErrorException.Forbidden("environment_admin_required", "仅平台管理员或该环境管理员可维护成员。");
        }
    }

    private static EnvironmentMemberSummary ToSummary(EnvironmentMembership item)
        => new(item.Id, item.EnvironmentId, item.UserId, item.Role, item.CreatedAtUtc, item.UpdatedAtUtc);

    private static string NormalizeRole(string role) => role.Trim().ToLowerInvariant();
}
