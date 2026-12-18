using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cardo.ControlPanel.Contracts;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ControlPanel.Services;

/// <summary>项目与环境空间的查询与生命周期管理。</summary>
public sealed partial class WorkspaceService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock)
{
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,47}$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugPattern();

    public async Task<AccessibleEnvironmentsResponse> GetAccessibleAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var isAdmin = principal.HasClaim(CardoDefaults.PermissionClaim, CardoPermissions.PlatformAdmin);
        if (isAdmin)
        {
            var all = await db.Environments
                .AsNoTracking()
                .Include(x => x.Project)
                .OrderByDescending(x => x.IsDefault)
                .ThenBy(x => x.Project!.Slug)
                .ThenBy(x => x.Slug)
                .ToListAsync(cancellationToken);

            return new AccessibleEnvironmentsResponse(
                true,
                all.Select(x => ToEnvSummary(x, EnvironmentRoles.Admin)).ToList());
        }

        var userId = ReadUserId(principal);
        if (userId is null)
        {
            return new AccessibleEnvironmentsResponse(false, []);
        }

        var memberships = await db.EnvironmentMemberships
            .AsNoTracking()
            .Include(x => x.Environment)
            .ThenInclude(x => x!.Project)
            .Where(x => x.UserId == userId.Value && x.Environment != null && x.Environment.Project != null)
            .OrderByDescending(x => x.Environment!.IsDefault)
            .ThenBy(x => x.Environment!.Project!.Slug)
            .ThenBy(x => x.Environment!.Slug)
            .ToListAsync(cancellationToken);

        return new AccessibleEnvironmentsResponse(
            false,
            memberships.Select(m => ToEnvSummary(m.Environment!, m.Role)).ToList());
    }

    public async Task<IReadOnlyList<ProjectSummary>> ListProjectsAsync(CancellationToken cancellationToken)
    {
        var counts = await db.Environments
            .AsNoTracking()
            .GroupBy(x => x.ProjectId)
            .Select(g => new { ProjectId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ProjectId, x => x.Count, cancellationToken);

        var projects = await db.Projects
            .AsNoTracking()
            .OrderByDescending(x => x.IsDefault)
            .ThenBy(x => x.Slug)
            .ToListAsync(cancellationToken);

        return projects
            .Select(p => ToProjectSummary(p, counts.GetValueOrDefault(p.Id)))
            .ToList();
    }

    public async Task<ProjectSummary> CreateProjectAsync(
        CreateProjectRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var slug = NormalizeSlug(request.Slug);
        var name = request.Name.Trim();
        if (await db.Projects.AnyAsync(x => x.Slug == slug, cancellationToken))
        {
            throw BusinessErrorException.Conflict("project_slug_exists", "项目标识已存在。");
        }

        var now = clock.UtcNow;
        var project = new Project
        {
            Id = Guid.NewGuid(),
            Slug = slug,
            Name = name,
            Description = NormalizeOptional(request.Description),
            IsDefault = false,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "workspace.project.create",
            actorId,
            actorName,
            "project",
            project.Id.ToString(),
            JsonSerializer.Serialize(new { project.Slug, project.Name }),
            ip,
            cancellationToken);

        return ToProjectSummary(project, 0);
    }

    public async Task<ProjectSummary> UpdateProjectAsync(
        Guid id,
        UpdateProjectRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var project = await db.Projects.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw BusinessErrorException.NotFound("项目");

        project.Name = request.Name.Trim();
        project.Description = NormalizeOptional(request.Description);
        project.UpdatedAtUtc = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        var envCount = await db.Environments.CountAsync(x => x.ProjectId == id, cancellationToken);
        await audit.WriteAsync(
            "workspace.project.update",
            actorId,
            actorName,
            "project",
            project.Id.ToString(),
            JsonSerializer.Serialize(new { project.Slug, project.Name }),
            ip,
            cancellationToken);

        return ToProjectSummary(project, envCount);
    }

    public async Task DeleteProjectAsync(
        Guid id,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var project = await db.Projects.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw BusinessErrorException.NotFound("项目");

        if (project.IsDefault)
        {
            throw BusinessErrorException.Conflict("default_project_locked", "默认项目不可删除。");
        }

        if (await db.Environments.AnyAsync(x => x.ProjectId == id, cancellationToken))
        {
            throw BusinessErrorException.Conflict("project_not_empty", "请先删除项目下的全部环境。");
        }

        db.Projects.Remove(project);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "workspace.project.delete",
            actorId,
            actorName,
            "project",
            project.Id.ToString(),
            JsonSerializer.Serialize(new { project.Slug }),
            ip,
            cancellationToken);
    }

    public static Dictionary<string, string[]> ValidateProject(string? slug, string? name, bool requireSlug)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (requireSlug)
        {
            var normalized = NormalizeSlug(slug ?? string.Empty);
            if (!SlugPattern().IsMatch(normalized))
            {
                errors["slug"] = ["标识须以小写字母或数字开头，仅允许小写字母、数字和连字符，最长 48 字符。"];
            }
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            errors["name"] = ["名称不能为空且不超过 100 字符。"];
        }

        return errors;
    }

    public static Dictionary<string, string[]> ValidateEnvironment(string? slug, string? name, string? tier, bool requireSlug)
    {
        var errors = ValidateProject(slug, name, requireSlug);
        var normalizedTier = NormalizeTier(tier ?? string.Empty);
        if (!EnvironmentTiers.All.Contains(normalizedTier, StringComparer.Ordinal))
        {
            errors["tier"] = ["环境级别仅支持 development、staging 或 production。"];
        }

        return errors;
    }

    private static ProjectSummary ToProjectSummary(Project p, int envCount)
        => new(p.Id, p.Slug, p.Name, p.Description, p.IsDefault, p.CreatedAtUtc, p.UpdatedAtUtc, envCount);

    private static EnvironmentSummary ToEnvSummary(WorkspaceEnvironment env, string role)
        => new(
            env.Id,
            env.ProjectId,
            env.Project?.Slug ?? WorkspaceDefaults.DefaultProjectSlug,
            env.Project?.Name ?? WorkspaceDefaults.DefaultProjectName,
            env.Slug,
            env.Name,
            env.Tier,
            env.Description,
            env.IsDefault,
            role,
            env.RequireApprovalForDeploy,
            env.RequireMfaForRelease,
            env.CreatedAtUtc,
            env.UpdatedAtUtc);

    private static Guid? ReadUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static string NormalizeSlug(string slug) => slug.Trim().ToLowerInvariant();
    private static string NormalizeTier(string tier) => tier.Trim().ToLowerInvariant();
    private static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
