using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>物理网关对项目环境的授权管理与准入查询。</summary>
public sealed class GatewayGrantService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<GatewayGrantResponse>> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        if (!await db.GatewayDeployments.AnyAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken))
        {
            throw BusinessErrorException.NotFound("网关部署");
        }

        var grants = await db.GatewayEnvironmentGrants
            .AsNoTracking()
            .Include(x => x.Environment)
            .ThenInclude(x => x!.Project)
            .Where(x => x.DeploymentId == deploymentId)
            .OrderBy(x => x.Environment!.Project!.Slug)
            .ThenBy(x => x.Environment!.Slug)
            .ToListAsync(cancellationToken);

        return grants.Select(ToResponse).ToList();
    }

    public async Task<GatewayGrantResponse> UpsertAsync(
        Guid deploymentId,
        Guid environmentId,
        UpsertGatewayGrantRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (!await db.GatewayDeployments.AnyAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken))
        {
            throw BusinessErrorException.NotFound("网关部署");
        }

        var env = await db.Environments
            .Include(x => x.Project)
            .FirstOrDefaultAsync(x => x.Id == environmentId, cancellationToken)
            ?? throw BusinessErrorException.NotFound("环境");

        var hostnames = GatewayGrantPolicy.NormalizeHostnames(request.AllowedHostnames);
        var prefixes = GatewayGrantPolicy.NormalizePathPrefixes(request.AllowedPathPrefixes);
        var now = clock.UtcNow;

        var grant = await db.GatewayEnvironmentGrants
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId,
                cancellationToken);

        if (grant is null)
        {
            grant = new GatewayEnvironmentGrant
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deploymentId,
                EnvironmentId = environmentId,
                AllowedHostnames = hostnames,
                AllowedPathPrefixes = prefixes,
                AllowStreamRoutes = request.AllowStreamRoutes,
                AllowNativeResources = request.AllowNativeResources,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
                CreatedByUserId = actor.Id,
                Environment = env,
            };
            db.GatewayEnvironmentGrants.Add(grant);
        }
        else
        {
            grant.AllowedHostnames = hostnames;
            grant.AllowedPathPrefixes = prefixes;
            grant.AllowStreamRoutes = request.AllowStreamRoutes;
            grant.AllowNativeResources = request.AllowNativeResources;
            grant.UpdatedAtUtc = now;
            grant.Environment = env;
        }

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "gateway.grant.upserted",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new
            {
                environment_id = environmentId,
                allowed_hostnames = hostnames,
                allowed_path_prefixes = prefixes,
                request.AllowStreamRoutes,
                request.AllowNativeResources,
            }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(grant);
    }

    public async Task DeleteAsync(
        Guid deploymentId,
        Guid environmentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var grant = await db.GatewayEnvironmentGrants
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId,
                cancellationToken)
            ?? throw BusinessErrorException.NotFound("网关环境授权");

        if (await HasEnvironmentObjectsAsync(deploymentId, environmentId, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "gateway_grant_in_use",
                "目标环境在该网关下仍存在应用、路由、上游、消费者或证书绑定，请先清理后再取消授权。");
        }

        db.GatewayEnvironmentGrants.Remove(grant);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "gateway.grant.deleted",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { environment_id = environmentId }),
            actor.IpAddress,
            cancellationToken);
    }

    public async Task<GatewayEnvironmentGrant> RequireGrantAsync(
        Guid deploymentId,
        Guid environmentId,
        bool isPlatformAdmin,
        CancellationToken cancellationToken)
    {
        var grant = await db.GatewayEnvironmentGrants
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId,
                cancellationToken);

        if (grant is not null)
        {
            return grant;
        }

        if (isPlatformAdmin)
        {
            return new GatewayEnvironmentGrant
            {
                Id = Guid.Empty,
                DeploymentId = deploymentId,
                EnvironmentId = environmentId,
                AllowedHostnames = ["*"],
                AllowedPathPrefixes = [],
                AllowStreamRoutes = true,
                AllowNativeResources = true,
            };
        }

        throw BusinessErrorException.Forbidden(
            "gateway_grant_required",
            "当前环境未被授权使用该物理网关。");
    }

    public async Task EnsureDefaultGrantAsync(
        Guid deploymentId,
        Guid environmentId,
        CancellationToken cancellationToken)
    {
        if (await db.GatewayEnvironmentGrants.AnyAsync(
                x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId,
                cancellationToken))
        {
            return;
        }

        var now = clock.UtcNow;
        db.GatewayEnvironmentGrants.Add(new GatewayEnvironmentGrant
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            EnvironmentId = environmentId,
            AllowedHostnames = ["*"],
            AllowedPathPrefixes = [],
            AllowStreamRoutes = true,
            AllowNativeResources = true,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> HasEnvironmentObjectsAsync(
        Guid deploymentId,
        Guid environmentId,
        CancellationToken ct)
        => await db.GatewayApplications.AnyAsync(x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId, ct)
           || await db.GatewayRoutes.AnyAsync(x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId, ct)
           || await db.GatewayUpstreamClusters.AnyAsync(x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId, ct)
           || await db.GatewayConsumers.AnyAsync(x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId, ct)
           || await db.GatewayConsumerGroups.AnyAsync(x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId, ct)
           || await db.GatewayCertificateBindings.AnyAsync(x => x.DeploymentId == deploymentId && x.EnvironmentId == environmentId, ct);

    private static GatewayGrantResponse ToResponse(GatewayEnvironmentGrant grant)
        => new(
            grant.Id,
            grant.DeploymentId,
            grant.EnvironmentId,
            grant.Environment?.Project?.Slug ?? WorkspaceDefaults.DefaultProjectSlug,
            grant.Environment?.Project?.Name ?? WorkspaceDefaults.DefaultProjectName,
            grant.Environment?.Slug ?? WorkspaceDefaults.DefaultEnvironmentSlug,
            grant.Environment?.Name ?? WorkspaceDefaults.DefaultEnvironmentName,
            grant.Environment?.Tier ?? EnvironmentTiers.Production,
            grant.AllowedHostnames,
            grant.AllowedPathPrefixes,
            grant.AllowStreamRoutes,
            grant.AllowNativeResources,
            grant.CreatedAtUtc,
            grant.UpdatedAtUtc);
}
