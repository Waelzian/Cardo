using System.Security.Claims;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Http;
using Cardo.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Platform.Security;

/// <summary>
/// 解析请求头中的 <c>X-Cardo-Environment</c>，校验当前登录用户的环境访问权，
/// 并阻止 viewer 角色向环境隔离业务端点发起写操作。
/// </summary>
public sealed class EnvironmentContextMiddleware(RequestDelegate next)
{
    private static readonly PathString[] BypassPrefixes =
    [
        "/api/health",
        "/api/setup",
        "/api/panel-auth",
        "/api/auth",
        "/api/break-glass",
        "/api/identity",
        "/api/environments/accessible",
        "/api/projects",
        "/api/environments",
    ];

    private static readonly PathString[] ScopedWritePrefixes =
    [
        "/api/apps/deployments",
        "/api/apps/operations",
        "/api/certificates",
        "/api/gateway/applications",
        "/api/gateway/routes",
        "/api/gateway/clusters",
        "/api/gateway/destinations",
        "/api/gateway/consumers",
        "/api/gateway/consumer-groups",
        "/api/gateway/certificate-bindings",
        "/api/gateway/exposures",
        "/api/control/route-policies",
        "/api/control/settings/alert-channels",
        "/api/servers/alert-rules",
        "/api/servers/alerts",
    ];

    public async Task InvokeAsync(
        HttpContext context,
        CardoDbContext db,
        EnvironmentContext envContext,
        ApiErrorWriter errorWriter)
    {
        var path = context.Request.Path;
        if (!path.StartsWithSegments("/api")
            || context.User.Identity?.IsAuthenticated != true
            || IsAgentIdentity(context.User)
            || MatchesAny(path, BypassPrefixes))
        {
            await next(context);
            return;
        }

        var rawHeader = context.Request.Headers[WorkspaceDefaults.EnvironmentHeader].FirstOrDefault()?.Trim();
        var isAdmin = context.User.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin);

        if (isAdmin)
        {
            var resolved = await ResolveForPlatformAdminAsync(db, rawHeader, context.RequestAborted);
            if (resolved is null)
            {
                await errorWriter.WriteAsync(
                    context,
                    StatusCodes.Status404NotFound,
                    "environment_not_found",
                    "指定的项目或环境不存在。",
                    cancellationToken: context.RequestAborted);
                return;
            }

            envContext.SetResolved(
                resolved.Id,
                resolved.ProjectId,
                resolved.Project?.Slug ?? WorkspaceDefaults.DefaultProjectSlug,
                resolved.Slug,
                resolved.Tier,
                EnvironmentRoles.Admin,
                isPlatformAdmin: true,
                resolved.RequireApprovalForDeploy,
                resolved.RequireMfaForRelease);
        }
        else
        {
            var userId = ReadUserId(context.User);
            if (userId is null)
            {
                await errorWriter.WriteAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    "environment_forbidden",
                    "无法识别当前用户身份，拒绝访问环境资源。",
                    cancellationToken: context.RequestAborted);
                return;
            }

            var membership = await ResolveMembershipAsync(db, userId.Value, rawHeader, context.RequestAborted);
            if (membership?.Environment is null)
            {
                var message = string.IsNullOrWhiteSpace(rawHeader)
                    ? "当前账号尚未被分配任何环境访问权限。"
                    : "无权访问指定的项目或环境。";
                await errorWriter.WriteAsync(
                    context,
                    StatusCodes.Status403Forbidden,
                    "environment_forbidden",
                    message,
                    cancellationToken: context.RequestAborted);
                return;
            }

            var env = membership.Environment;
            envContext.SetResolved(
                env.Id,
                env.ProjectId,
                env.Project?.Slug ?? WorkspaceDefaults.DefaultProjectSlug,
                env.Slug,
                env.Tier,
                membership.Role,
                isPlatformAdmin: false,
                env.RequireApprovalForDeploy,
                env.RequireMfaForRelease);
        }

        if (IsMutatingMethod(context.Request.Method)
            && MatchesAny(path, ScopedWritePrefixes)
            && !envContext.CanWrite)
        {
            await errorWriter.WriteAsync(
                context,
                StatusCodes.Status403Forbidden,
                "environment_read_only",
                "当前环境角色仅允许只读访问，不能执行写操作。",
                cancellationToken: context.RequestAborted);
            return;
        }

        await next(context);
    }

    private static async Task<WorkspaceEnvironment?> ResolveForPlatformAdminAsync(
        CardoDbContext db,
        string? rawHeader,
        CancellationToken cancellationToken)
    {
        var query = db.Environments.AsNoTracking().Include(x => x.Project);
        if (string.IsNullOrWhiteSpace(rawHeader))
        {
            return await query.FirstOrDefaultAsync(
                       x => x.Id == WorkspaceDefaults.DefaultEnvironmentId,
                       cancellationToken)
                   ?? await query.OrderByDescending(x => x.IsDefault)
                       .ThenBy(x => x.CreatedAtUtc)
                       .FirstOrDefaultAsync(cancellationToken);
        }

        if (Guid.TryParse(rawHeader, out var envId))
        {
            return await query.FirstOrDefaultAsync(x => x.Id == envId, cancellationToken);
        }

        if (TryParseSlugPair(rawHeader, out var projectSlug, out var envSlug))
        {
            return await query.FirstOrDefaultAsync(
                x => x.Project != null && x.Project.Slug == projectSlug && x.Slug == envSlug,
                cancellationToken);
        }

        return null;
    }

    private static async Task<EnvironmentMembership?> ResolveMembershipAsync(
        CardoDbContext db,
        Guid userId,
        string? rawHeader,
        CancellationToken cancellationToken)
    {
        var memberships = await db.EnvironmentMemberships
            .AsNoTracking()
            .Include(x => x.Environment)
            .ThenInclude(x => x!.Project)
            .Where(x => x.UserId == userId)
            .ToListAsync(cancellationToken);

        if (memberships.Count == 0)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(rawHeader))
        {
            return memberships
                .OrderByDescending(x => x.Environment?.IsDefault ?? false)
                .ThenBy(x => x.Environment?.Project?.Slug, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Environment?.Slug, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        if (Guid.TryParse(rawHeader, out var envId))
        {
            return memberships.FirstOrDefault(x => x.EnvironmentId == envId);
        }

        if (TryParseSlugPair(rawHeader, out var projectSlug, out var envSlug))
        {
            return memberships.FirstOrDefault(x =>
                x.Environment?.Project is not null
                && string.Equals(x.Environment.Project.Slug, projectSlug, StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.Environment.Slug, envSlug, StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    private static bool TryParseSlugPair(string raw, out string projectSlug, out string envSlug)
    {
        var parts = raw.Split('/', 2, StringSplitOptions.TrimEntries);
        if (parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0)
        {
            projectSlug = parts[0].ToLowerInvariant();
            envSlug = parts[1].ToLowerInvariant();
            return true;
        }

        projectSlug = string.Empty;
        envSlug = string.Empty;
        return false;
    }

    private static Guid? ReadUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static bool IsAgentIdentity(ClaimsPrincipal principal)
        => principal.HasClaim(c => c.Type == CardoDefaults.AgentIdClaim || c.Type == CardoDefaults.ServerAgentIdClaim);

    private static bool MatchesAny(PathString path, PathString[] prefixes)
    {
        foreach (var prefix in prefixes)
        {
            if (path.StartsWithSegments(prefix))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMutatingMethod(string method)
        => HttpMethods.IsPost(method)
           || HttpMethods.IsPut(method)
           || HttpMethods.IsPatch(method)
           || HttpMethods.IsDelete(method);
}
