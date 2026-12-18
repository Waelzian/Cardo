using System.Text.Json;
using Cardo.ControlPanel.Contracts;
using Cardo.Data.Entities;
using Cardo.Platform.Http;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ControlPanel.Services;

public sealed partial class WorkspaceService
{
    public async Task<IReadOnlyList<EnvironmentSummary>> ListEnvironmentsAsync(
        Guid projectId,
        CancellationToken cancellationToken)
    {
        if (!await db.Projects.AnyAsync(x => x.Id == projectId, cancellationToken))
        {
            throw BusinessErrorException.NotFound("项目");
        }

        var items = await db.Environments
            .AsNoTracking()
            .Include(x => x.Project)
            .Where(x => x.ProjectId == projectId)
            .OrderByDescending(x => x.IsDefault)
            .ThenBy(x => x.Slug)
            .ToListAsync(cancellationToken);

        return items.Select(x => ToEnvSummary(x, EnvironmentRoles.Admin)).ToList();
    }

    public async Task<EnvironmentSummary> CreateEnvironmentAsync(
        Guid projectId,
        CreateEnvironmentRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var project = await db.Projects.FirstOrDefaultAsync(x => x.Id == projectId, cancellationToken)
            ?? throw BusinessErrorException.NotFound("项目");

        var slug = NormalizeSlug(request.Slug);
        if (await db.Environments.AnyAsync(x => x.ProjectId == projectId && x.Slug == slug, cancellationToken))
        {
            throw BusinessErrorException.Conflict("environment_slug_exists", "当前项目下已存在相同环境标识。");
        }

        var now = clock.UtcNow;
        var tier = NormalizeTier(request.Tier);
        var defaultStrict = tier == EnvironmentTiers.Production;
        var env = new WorkspaceEnvironment
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Slug = slug,
            Name = request.Name.Trim(),
            Tier = tier,
            Description = NormalizeOptional(request.Description),
            IsDefault = false,
            RequireApprovalForDeploy = request.RequireApprovalForDeploy ?? defaultStrict,
            RequireMfaForRelease = request.RequireMfaForRelease ?? defaultStrict,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Project = project,
        };

        db.Environments.Add(env);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "workspace.environment.create",
            actorId,
            actorName,
            "environment",
            env.Id.ToString(),
            JsonSerializer.Serialize(new { projectId, env.Slug, env.Tier }),
            ip,
            cancellationToken);

        return ToEnvSummary(env, EnvironmentRoles.Admin);
    }

    public async Task<EnvironmentSummary> UpdateEnvironmentAsync(
        Guid id,
        UpdateEnvironmentRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var env = await db.Environments.Include(x => x.Project).FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw BusinessErrorException.NotFound("环境");

        env.Name = request.Name.Trim();
        env.Tier = NormalizeTier(request.Tier);
        env.Description = NormalizeOptional(request.Description);
        if (request.RequireApprovalForDeploy is { } reqApproval)
        {
            env.RequireApprovalForDeploy = reqApproval;
        }

        if (request.RequireMfaForRelease is { } reqMfa)
        {
            env.RequireMfaForRelease = reqMfa;
        }

        env.UpdatedAtUtc = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "workspace.environment.update",
            actorId,
            actorName,
            "environment",
            env.Id.ToString(),
            JsonSerializer.Serialize(new { env.Slug, env.Name, env.Tier }),
            ip,
            cancellationToken);

        return ToEnvSummary(env, EnvironmentRoles.Admin);
    }

    public async Task DeleteEnvironmentAsync(
        Guid id,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var env = await db.Environments.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw BusinessErrorException.NotFound("环境");

        if (env.IsDefault)
        {
            throw BusinessErrorException.Conflict("default_environment_locked", "默认环境不可删除。");
        }

        if (await HasScopedResourcesAsync(id, cancellationToken))
        {
            throw BusinessErrorException.Conflict("environment_not_empty", "该环境中仍存在业务资源，请先清理后再删除。");
        }

        db.Environments.Remove(env);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "workspace.environment.delete",
            actorId,
            actorName,
            "environment",
            env.Id.ToString(),
            JsonSerializer.Serialize(new { env.ProjectId, env.Slug }),
            ip,
            cancellationToken);
    }

    private async Task<bool> HasScopedResourcesAsync(Guid environmentId, CancellationToken ct)
        => await db.AppDeployments.AnyAsync(x => x.EnvironmentId == environmentId && x.DeletedAt == null, ct)
           || await db.Certificates.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.CertificateOrders.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.AlertRules.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.AlertEvents.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.AlertNotificationChannels.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.GatewayApplications.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.GatewayRoutes.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.GatewayUpstreamClusters.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.GatewayDestinations.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.GatewayConsumers.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.GatewayConsumerGroups.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.GatewayRoutePolicies.AnyAsync(x => x.EnvironmentId == environmentId, ct)
           || await db.GatewayCertificateBindings.AnyAsync(x => x.EnvironmentId == environmentId, ct);
}
