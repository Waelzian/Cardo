using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Models;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

public sealed partial class RouteService
{
    internal async Task<GatewayRoute> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayRoutes
               .Include(x => x.Application)
               .Include(x => x.UpstreamCluster)
               .Include(x => x.ConsumerBindings)
                   .ThenInclude(x => x.Consumer)
               .Include(x => x.ConsumerBindings)
                   .ThenInclude(x => x.ConsumerGroup)
               .FirstOrDefaultAsync(x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId, cancellationToken)
           ?? throw BusinessErrorException.NotFound("路由");

    private async Task<GatewayUpstreamCluster> FindClusterAsync(
        Guid? clusterId,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        if (clusterId is null)
        {
            throw BusinessErrorException.Invalid("invalid_cluster", "路由必须选择上游集群。");
        }

        var cluster = await db.GatewayUpstreamClusters
                          .Include(x => x.Destinations)
                          .FirstOrDefaultAsync(
                              x => x.Id == clusterId && x.EnvironmentId == envContext.EnvironmentId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("上游集群");

        if (cluster.DeploymentId != deploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_cluster", "上游集群不属于该部署。");
        }

        return cluster;
    }

    private async Task<IReadOnlyList<GatewayRoute>> LoadSiblingsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayRoutes
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

    private async Task<IReadOnlyList<string>> LoadServerSnisAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var bindings = await db.GatewayCertificateBindings
            .Where(x => x.DeploymentId == deploymentId && x.Usage == CertificateUsages.Server)
            .ToListAsync(cancellationToken);

        var descriptors = await certificates.FindManyAsync(
            bindings.Select(x => x.CertificateId).Distinct().ToList(),
            cancellationToken);

        var now = clock.UtcNow;

        return bindings
            .Where(x => x.AppliedMaterialVersion > 0 || x.Status == CertificateBindingStatuses.Applied)
            .Where(x => descriptors.TryGetValue(x.CertificateId, out var certificate)
                        && (certificate.Status is CertificateStatuses.Issued or CertificateStatuses.Expiring)
                        && (certificate.ExpiresAt is null || certificate.ExpiresAt > now))
            .SelectMany(x => x.Snis)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<CatalogResource?> FindResourceAsync(
        GatewayApplication application,
        CancellationToken cancellationToken)
    {
        if (application.ResourceIdentifier is null)
        {
            return null;
        }

        return await catalog.FindAsync(application.ResourceIdentifier, cancellationToken);
    }

    private async Task EnsureNameAvailableAsync(
        Guid applicationId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayRoutes.AnyAsync(
            x => x.ApplicationId == applicationId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_route", "该应用下已存在同名路由。");
        }
    }

    private static void Apply(GatewayRoute route, RouteValues values, DateTimeOffset now)
    {
        route.Kind = values.Kind;
        route.ApplicationId = values.ApplicationId;
        route.UpstreamClusterId = values.UpstreamClusterId;
        route.Name = values.Name;
        route.Description = values.Description;
        route.Hosts = [.. values.Hosts];
        route.Paths = RouteModelJson.SerializePaths(values.Paths);
        route.Vars = RouteModelJson.SerializeConditions(values.Vars);
        route.RemoteAddrs = [.. values.RemoteAddrs];
        route.Methods = [.. values.Methods];
        route.MethodScopes = RouteModelJson.SerializeMethodScopes(values.MethodScopes);
        route.Priority = values.Priority;
        route.EnableWebsocket = values.EnableWebsocket;
        route.Protection = values.Protection;
        route.TrafficSplit = RouteModelJson.SerializeTrafficSplit(values.TrafficSplit);
        route.ServerAddr = values.ServerAddr;
        route.ServerPort = values.ServerPort;
        route.RemoteAddr = values.RemoteAddr;
        route.Sni = values.Sni;
        route.Snis = [.. values.Snis];
        route.TlsPassthrough = values.TlsPassthrough;
        route.Enabled = true;
        route.UpdatedAt = now;
    }

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_route",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
