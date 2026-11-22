using System.Net;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署内的上游集群与目标实例。集群名称部署内唯一；至少一个启用目标才能发布；
/// 被路由引用时不能删除。停用目标从节点表移除。
/// </summary>
public sealed class ClusterService(
    CardoDbContext db,
    DeploymentService deployments,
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
            .Where(x => x.DeploymentId == deploymentId);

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
        var values = Validate(request);
        await EnsureNameAvailableAsync(deploymentId, null, values.Name, cancellationToken);

        var now = clock.UtcNow;
        var cluster = new GatewayUpstreamCluster
        {
            Id = Guid.CreateVersion7(),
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
        var values = Validate(request.Cluster);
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

        db.GatewayUpstreamClusters.Remove(cluster);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.upstream.deleted", id, actor, cancellationToken);
    }

    public async Task<IReadOnlyList<DestinationResponse>> ListDestinationsAsync(
        Guid clusterId,
        CancellationToken cancellationToken)
    {
        var cluster = await FindAsync(clusterId, cancellationToken);
        return cluster.Destinations
            .OrderBy(x => x.Host)
            .ThenBy(x => x.Port)
            .Select(x => ToResponse(db, x))
            .ToList();
    }

    public async Task<DestinationResponse> CreateDestinationAsync(
        Guid clusterId,
        CreateDestinationRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var cluster = await FindAsync(clusterId, cancellationToken);
        var (host, port, weight) = ValidateDestination(request.Host, request.Port, request.Weight);
        await EnsureDestinationAvailableAsync(clusterId, null, host, port, cancellationToken);

        var now = clock.UtcNow;
        var destination = new GatewayDestination
        {
            Id = Guid.CreateVersion7(),
            ClusterId = clusterId,
            Host = host,
            Port = port,
            Weight = weight,
            Enabled = request.Enabled,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.GatewayDestinations.Add(destination);
        cluster.UpdatedAt = now;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_destination", "该集群已存在相同地址与端口的目标。");
        }

        await WriteAuditAsync("gateway.destination.created", destination.Id, actor, cancellationToken);
        await db.Entry(destination).ReloadAsync(cancellationToken);
        return ToResponse(db, destination);
    }

    public async Task<DestinationResponse> UpdateDestinationAsync(
        Guid destinationId,
        UpdateDestinationRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var destination = await db.GatewayDestinations
                              .FirstOrDefaultAsync(x => x.Id == destinationId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("上游目标");

        var (host, port, weight) = ValidateDestination(request.Host, request.Port, request.Weight);
        await EnsureDestinationAvailableAsync(
            destination.ClusterId,
            destinationId,
            host,
            port,
            cancellationToken);

        RowVersion.Apply(db, destination, request.Version);
        destination.Host = host;
        destination.Port = port;
        destination.Weight = weight;
        destination.Enabled = request.Enabled;
        destination.UpdatedAt = clock.UtcNow;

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
            throw BusinessErrorException.Conflict("duplicate_destination", "该集群已存在相同地址与端口的目标。");
        }

        await WriteAuditAsync("gateway.destination.updated", destination.Id, actor, cancellationToken);
        return ToResponse(db, destination);
    }

    public async Task DeleteDestinationAsync(
        Guid destinationId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var destination = await db.GatewayDestinations
                              .FirstOrDefaultAsync(x => x.Id == destinationId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("上游目标");

        db.GatewayDestinations.Remove(destination);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.destination.deleted", destinationId, actor, cancellationToken);
    }

    internal async Task<GatewayUpstreamCluster> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayUpstreamClusters
               .Include(x => x.Destinations)
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("上游集群");

    private static ClusterValues Validate(ClusterUpsertRequest request)
    {
        var name = GatewayValidation.RequiredText(request.Name, 100, "上游名称");
        var scheme = request.Scheme?.Trim().ToLowerInvariant() ?? string.Empty;

        if (scheme is not ("http" or "https"))
        {
            throw BusinessErrorException.Invalid("invalid_scheme", "上游协议只能是 http 或 https。");
        }

        if (!UpstreamLoadBalancers.IsValid(request.LbType))
        {
            throw BusinessErrorException.Invalid("invalid_lb", "负载均衡只能是 roundrobin 或 least_conn。");
        }

        if (!UpstreamPassHosts.IsValid(request.PassHost))
        {
            throw BusinessErrorException.Invalid("invalid_pass_host", "pass_host 只能是 node 或 rewrite。");
        }

        var upstreamHost = GatewayValidation.OptionalText(request.UpstreamHost, 255, "上游 Host");

        if (request.PassHost == UpstreamPassHosts.Rewrite && upstreamHost is null)
        {
            throw BusinessErrorException.Invalid("missing_upstream_host", "pass_host=rewrite 时必须填写上游 Host。");
        }

        if (upstreamHost is not null && !IsValidHost(upstreamHost))
        {
            throw BusinessErrorException.Invalid("invalid_upstream_host", "上游 Host 不是合法主机名。");
        }

        ValidateTimeout(request.ConnectTimeout, "连接超时");
        ValidateTimeout(request.SendTimeout, "发送超时");
        ValidateTimeout(request.ReadTimeout, "读取超时");

        if (request.Retries is < 0 or > 5)
        {
            throw BusinessErrorException.Invalid("invalid_retries", "重试次数需在 0 到 5 之间。");
        }

        var healthPath = GatewayValidation.OptionalText(request.HealthCheckPath, 255, "健康检查路径") ?? "/";

        if (!healthPath.StartsWith('/'))
        {
            throw BusinessErrorException.Invalid("invalid_health_path", "健康检查路径必须以 / 开头。");
        }

        if (request.HealthCheckInterval is < 1 or > 3600
            || request.HealthCheckTimeout is < 1 or > 3600)
        {
            throw BusinessErrorException.Invalid("invalid_health_interval", "健康检查间隔与超时需在 1 到 3600 秒之间。");
        }

        if (request.HealthCheckHealthy is < 1 or > 100 || request.HealthCheckUnhealthy is < 1 or > 100)
        {
            throw BusinessErrorException.Invalid("invalid_health_threshold", "健康/不健康阈值需在 1 到 100 之间。");
        }

        return new ClusterValues(
            name,
            GatewayValidation.OptionalText(request.Description, 500, "上游描述"),
            scheme,
            request.LbType,
            request.PassHost,
            upstreamHost,
            request.ConnectTimeout,
            request.SendTimeout,
            request.ReadTimeout,
            request.Retries,
            request.HealthCheckEnabled,
            healthPath,
            request.HealthCheckInterval,
            request.HealthCheckTimeout,
            request.HealthCheckHealthy,
            request.HealthCheckUnhealthy);
    }

    private static void ValidateTimeout(decimal value, string field)
    {
        if (value <= 0 || value > 999.999m)
        {
            throw BusinessErrorException.Invalid("invalid_timeout", $"{field}需在 0.001 到 999.999 秒之间。");
        }
    }

    private static (string Host, int Port, int Weight) ValidateDestination(
        string? hostValue,
        int port,
        int weight)
    {
        var host = GatewayValidation.RequiredText(hostValue, 255, "目标地址");

        if (!IsValidHost(host))
        {
            throw BusinessErrorException.Invalid("invalid_host", "目标地址必须是 IP 或主机名，不含协议与端口。");
        }

        if (port is < 1 or > 65535)
        {
            throw BusinessErrorException.Invalid("invalid_port", "端口需在 1 到 65535 之间。");
        }

        if (weight is < 1 or > 1000)
        {
            throw BusinessErrorException.Invalid("invalid_weight", "权重需在 1 到 1000 之间。");
        }

        return (host, port, weight);
    }

    private static bool IsValidHost(string host)
        => host.Length is > 0 and <= 255
           && !host.Contains("://", StringComparison.Ordinal)
           && !host.Contains('/', StringComparison.Ordinal)
           && (IPAddress.TryParse(host, out _)
               || host.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '.' or ':'));

    private static void Apply(GatewayUpstreamCluster cluster, ClusterValues values, DateTimeOffset now)
    {
        cluster.Name = values.Name;
        cluster.Description = values.Description;
        cluster.Scheme = values.Scheme;
        cluster.LbType = values.LbType;
        cluster.PassHost = values.PassHost;
        cluster.UpstreamHost = values.UpstreamHost;
        cluster.ConnectTimeout = values.ConnectTimeout;
        cluster.SendTimeout = values.SendTimeout;
        cluster.ReadTimeout = values.ReadTimeout;
        cluster.Retries = values.Retries;
        cluster.HealthCheckEnabled = values.HealthCheckEnabled;
        cluster.HealthCheckPath = values.HealthCheckPath;
        cluster.HealthCheckInterval = values.HealthCheckInterval;
        cluster.HealthCheckTimeout = values.HealthCheckTimeout;
        cluster.HealthCheckHealthy = values.HealthCheckHealthy;
        cluster.HealthCheckUnhealthy = values.HealthCheckUnhealthy;
        cluster.UpdatedAt = now;
    }

    private async Task EnsureNameAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayUpstreamClusters.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_cluster", "该部署下已存在同名上游集群。");
        }
    }

    private async Task EnsureDestinationAvailableAsync(
        Guid clusterId,
        Guid? excludeId,
        string host,
        int port,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayDestinations.AnyAsync(
            x => x.ClusterId == clusterId
                 && x.Host == host
                 && x.Port == port
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_destination", "该集群已存在相同地址与端口的目标。");
        }
    }

    private async Task<Dictionary<Guid, int>> RouteCountsAsync(
        IReadOnlyList<Guid> clusterIds,
        CancellationToken cancellationToken)
    {
        if (clusterIds.Count == 0)
        {
            return [];
        }

        return await db.GatewayRoutes
            .Where(x => clusterIds.Contains(x.UpstreamClusterId))
            .GroupBy(x => x.UpstreamClusterId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);
    }

    private static ClusterResponse ToResponse(CardoDbContext db, GatewayUpstreamCluster cluster, int routeCount)
        => new(
            cluster.Id,
            cluster.DeploymentId,
            cluster.Name,
            cluster.Description,
            cluster.Scheme,
            cluster.LbType,
            cluster.PassHost,
            cluster.UpstreamHost,
            cluster.ConnectTimeout,
            cluster.SendTimeout,
            cluster.ReadTimeout,
            cluster.Retries,
            cluster.HealthCheckEnabled,
            cluster.HealthCheckPath,
            cluster.HealthCheckInterval,
            cluster.HealthCheckTimeout,
            cluster.HealthCheckHealthy,
            cluster.HealthCheckUnhealthy,
            routeCount,
            cluster.Destinations
                .OrderBy(x => x.Host)
                .ThenBy(x => x.Port)
                .Select(x => ToResponse(db, x))
                .ToList(),
            cluster.CreatedAt,
            cluster.UpdatedAt,
            RowVersion.Read(db, cluster));

    private static DestinationResponse ToResponse(CardoDbContext db, GatewayDestination destination)
        => new(
            destination.Id,
            destination.ClusterId,
            destination.Host,
            destination.Port,
            destination.Weight,
            destination.Enabled,
            destination.CreatedAt,
            destination.UpdatedAt,
            RowVersion.Read(db, destination));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            action.Contains("destination", StringComparison.Ordinal)
                ? "gateway_destination"
                : "gateway_upstream",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);

    private sealed record ClusterValues(
        string Name,
        string? Description,
        string Scheme,
        string LbType,
        string PassHost,
        string? UpstreamHost,
        decimal ConnectTimeout,
        decimal SendTimeout,
        decimal ReadTimeout,
        int Retries,
        bool HealthCheckEnabled,
        string HealthCheckPath,
        int HealthCheckInterval,
        int HealthCheckTimeout,
        int HealthCheckHealthy,
        int HealthCheckUnhealthy);
}
