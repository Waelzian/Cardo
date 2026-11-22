using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署克隆：把源部署的当前草稿深拷贝到同环境的空部署，为所有实体生成全新 ID
/// 并重映射引用。一次性复制，不复制发布、快照、运行时观测与凭据。
/// </summary>
public sealed class CloneService(CardoDbContext db, DeploymentService deployments, AuditEventWriter audit, IClock clock)
{
    public async Task<CloneResponse> CloneAsync(
        Guid sourceDeploymentId,
        CloneRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (sourceDeploymentId == request.TargetDeploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_clone_target", "源部署与目标部署不能相同。");
        }

        var source = await deployments.FindAsync(sourceDeploymentId, cancellationToken);
        var target = await deployments.FindAsync(request.TargetDeploymentId, cancellationToken);

        if (source.EnvironmentId != target.EnvironmentId)
        {
            throw BusinessErrorException.Conflict(
                "cross_environment_clone",
                "只允许在同一个环境内克隆部署。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(target.Id)],
            cancellationToken);

        await EnsureTargetEmptyAsync(target.Id, cancellationToken);

        var (applications, routes, clusters, destinations) =
            await CopyConfigurationAsync(source.Id, target.Id, actor, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.deployment.config.cloned",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            target.Id.ToString(),
            System.Text.Json.JsonSerializer.Serialize(new
            {
                source_deployment_id = source.Id,
                target_deployment_id = target.Id,
                applications,
                routes,
                clusters,
                destinations,
            }),
            actor.IpAddress,
            cancellationToken);

        return new CloneResponse(source.Id, target.Id, applications, routes, clusters, destinations);
    }

    private async Task EnsureTargetEmptyAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var hasConfiguration = await db.GatewayApplications.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayUpstreamClusters.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayRoutes.AnyAsync(x => x.DeploymentId == targetId, cancellationToken);

        var hasHistory = await db.ConfigSnapshots.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                         || await db.GatewayReleases.AnyAsync(x => x.DeploymentId == targetId, cancellationToken);

        if (hasConfiguration || hasHistory)
        {
            throw BusinessErrorException.Conflict(
                "target_not_empty",
                "目标部署已有应用、路由、上游或发布历史，不能作为克隆目标。");
        }
    }

    private async Task<(int Apps, int Routes, int Clusters, int Destinations)> CopyConfigurationAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        var sourceClusters = await db.GatewayUpstreamClusters
            .Include(x => x.Destinations)
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var clusterMap = new Dictionary<Guid, Guid>();
        var destinationCount = 0;

        foreach (var cluster in sourceClusters)
        {
            var newId = Guid.CreateVersion7();
            clusterMap[cluster.Id] = newId;

            var copy = new GatewayUpstreamCluster
            {
                Id = newId,
                DeploymentId = targetId,
                Name = cluster.Name,
                Description = cluster.Description,
                Scheme = cluster.Scheme,
                LbType = cluster.LbType,
                PassHost = cluster.PassHost,
                UpstreamHost = cluster.UpstreamHost,
                ConnectTimeout = cluster.ConnectTimeout,
                SendTimeout = cluster.SendTimeout,
                ReadTimeout = cluster.ReadTimeout,
                Retries = cluster.Retries,
                HealthCheckEnabled = cluster.HealthCheckEnabled,
                HealthCheckPath = cluster.HealthCheckPath,
                HealthCheckInterval = cluster.HealthCheckInterval,
                HealthCheckTimeout = cluster.HealthCheckTimeout,
                HealthCheckHealthy = cluster.HealthCheckHealthy,
                HealthCheckUnhealthy = cluster.HealthCheckUnhealthy,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            };

            foreach (var destination in cluster.Destinations)
            {
                copy.Destinations.Add(new GatewayDestination
                {
                    Id = Guid.CreateVersion7(),
                    ClusterId = newId,
                    Host = destination.Host,
                    Port = destination.Port,
                    Weight = destination.Weight,
                    Enabled = destination.Enabled,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
                destinationCount++;
            }

            db.GatewayUpstreamClusters.Add(copy);
        }

        var sourceApplications = await db.GatewayApplications
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var applicationMap = new Dictionary<Guid, Guid>();

        foreach (var application in sourceApplications)
        {
            var newId = Guid.CreateVersion7();
            applicationMap[application.Id] = newId;

            db.GatewayApplications.Add(new GatewayApplication
            {
                Id = newId,
                DeploymentId = targetId,
                Name = application.Name,
                Description = application.Description,
                ResourceIdentifier = application.ResourceIdentifier,
                Enabled = application.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            });
        }

        var sourceRoutes = await db.GatewayRoutes
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        foreach (var route in sourceRoutes)
        {
            if (!applicationMap.TryGetValue(route.ApplicationId, out var applicationId)
                || !clusterMap.TryGetValue(route.UpstreamClusterId, out var clusterId))
            {
                // 源部署若存在脏引用，克隆直接失败而不是复制出不可发布的配置。
                throw BusinessErrorException.Conflict(
                    "source_config_invalid",
                    "源部署存在失效的应用或上游引用，请先修复后再克隆。");
            }

            db.GatewayRoutes.Add(new GatewayRoute
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = targetId,
                ApplicationId = applicationId,
                Name = route.Name,
                Description = route.Description,
                Hosts = [.. route.Hosts],
                Path = route.Path,
                PathType = route.PathType,
                Methods = [.. route.Methods],
                Priority = route.Priority,
                Protection = route.Protection,
                RequiredScopes = [.. route.RequiredScopes],
                UpstreamClusterId = clusterId,
                Plugins = route.Plugins,
                Enabled = route.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            });
        }

        return (sourceApplications.Count, sourceRoutes.Count, sourceClusters.Count, destinationCount);
    }
}
