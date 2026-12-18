using System.Net;
using Cardo.Certificates.Abstractions;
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
/// 部署内的上游集群与目标实例。集群名称部署内唯一；至少一个启用目标才能发布；
/// 被路由引用时不能删除。停用目标从节点表移除。
/// </summary>
public sealed partial class ClusterService(
    CardoDbContext db,
    DeploymentService deployments,
    ICertificateQuery certificates,
    IEnvironmentContext envContext,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<ClusterResponse>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var source = db.GatewayUpstreamClusters
            .Include(x => x.Destinations)
            .Include(x => x.TlsClientCertificateBinding)
            .Where(x => x.DeploymentId == deploymentId && x.EnvironmentId == envContext.EnvironmentId);

        if (query.NormalizedSearch is { } search)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var clusters = await source
            .OrderBy(x => x.Name)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var counts = await RouteCountsAsync(clusters.Select(x => x.Id).ToList(), cancellationToken);

        return new PagedResponse<ClusterResponse>(
            clusters.Select(x => ToResponse(db, x, counts.GetValueOrDefault(x.Id))).ToList(),
            total);
    }

    public async Task<ClusterResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var cluster = await FindAsync(id, cancellationToken);
        var counts = await RouteCountsAsync([id], cancellationToken);
        return ToResponse(db, cluster, counts.GetValueOrDefault(id));
    }

    public async Task<ClusterResponse> CreateAsync(
        Guid deploymentId,
        ClusterUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        var values = ClusterRules.Validate(request);
        await ValidateTlsCertificateAsync(values.TlsClientCertBindingId, deploymentId, cancellationToken);
        await EnsureNameAvailableAsync(deploymentId, null, values.Name, cancellationToken);

        var now = clock.UtcNow;
        var cluster = new GatewayUpstreamCluster
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = envContext.EnvironmentId,
            DeploymentId = deploymentId,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        Apply(cluster, values, now);
        db.GatewayUpstreamClusters.Add(cluster);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_cluster", "该部署下已存在同名上游集群。");
        }

        await WriteAuditAsync("gateway.upstream.created", cluster.Id, actor, cancellationToken);
        await db.Entry(cluster).ReloadAsync(cancellationToken);
        return ToResponse(db, cluster, 0);
    }

    public async Task<ClusterResponse> UpdateAsync(
        Guid id,
        UpdateClusterRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var cluster = await FindAsync(id, cancellationToken);
        await deployments.FindAsync(cluster.DeploymentId, cancellationToken);
        var values = ClusterRules.Validate(request.Cluster);
        await ValidateTlsCertificateAsync(values.TlsClientCertBindingId, cluster.DeploymentId, cancellationToken);
        await EnsureNameAvailableAsync(cluster.DeploymentId, id, values.Name, cancellationToken);

        RowVersion.Apply(db, cluster, request.Version);
        Apply(cluster, values, clock.UtcNow);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_cluster", "该部署下已存在同名上游集群。");
        }

        await WriteAuditAsync("gateway.upstream.updated", cluster.Id, actor, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var cluster = await FindAsync(id, cancellationToken);
        await deployments.FindAsync(cluster.DeploymentId, cancellationToken);
        var routes = await db.GatewayRoutes
            .Where(x => x.UpstreamClusterId == id)
            .Select(x => x.Name)
            .Take(10)
            .ToListAsync(cancellationToken);

        if (routes.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "cluster_in_use",
                $"该上游集群仍被路由引用：{string.Join('、', routes)}。");
        }

        var splitRoutes = await db.GatewayRoutes
            .Where(x => x.DeploymentId == cluster.DeploymentId)
            .ToListAsync(cancellationToken);

        var splitReferences = splitRoutes
            .Where(x => x.TrafficSplit.Contains(id.ToString(), StringComparison.Ordinal))
            .Select(x => x.Name)
            .Take(10)
            .ToList();

        if (splitReferences.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "cluster_in_use",
                $"该上游集群仍被分流规则引用：{string.Join('、', splitReferences)}。");
        }

        db.GatewayUpstreamClusters.Remove(cluster);
        await ResourcePatchCleanup.RemoveAsync(
            db,
            cluster.DeploymentId,
            SnapshotResourceKinds.Upstream,
            cluster.Id.ToString(),
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.upstream.deleted", id, actor, cancellationToken);
    }

    internal async Task<GatewayUpstreamCluster> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayUpstreamClusters
               .Include(x => x.Destinations)
               .Include(x => x.TlsClientCertificateBinding)
               .FirstOrDefaultAsync(x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId, cancellationToken)
           ?? throw BusinessErrorException.NotFound("上游集群");
}
