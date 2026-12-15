using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ClusterService
{
    private async Task<Dictionary<Guid, int>> RouteCountsAsync(
        IReadOnlyList<Guid> clusterIds,
        CancellationToken cancellationToken)
    {
        if (clusterIds.Count == 0)
        {
            return [];
        }

        return await db.GatewayRoutes
            .Where(x => x.UpstreamClusterId != null && clusterIds.Contains(x.UpstreamClusterId.Value))
            .GroupBy(x => x.UpstreamClusterId!.Value)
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
            cluster.HashOn,
            cluster.HashKey,
            cluster.PassHost,
            cluster.UpstreamHost,
            cluster.ConnectTimeout,
            cluster.SendTimeout,
            cluster.ReadTimeout,
            cluster.Retries,
            cluster.RetryTimeout,
            cluster.HealthCheckEnabled,
            cluster.HealthCheckType,
            cluster.HealthCheckPath,
            cluster.HealthCheckInterval,
            cluster.HealthCheckTimeout,
            cluster.HealthCheckHealthy,
            cluster.HealthCheckUnhealthy,
            cluster.PassiveHealthCheckEnabled,
            cluster.PassiveHealthyHttpStatuses,
            cluster.PassiveUnhealthyHttpStatuses,
            cluster.PassiveHealthySuccesses,
            cluster.PassiveUnhealthyHttpFailures,
            cluster.PassiveUnhealthyTcpFailures,
            cluster.PassiveUnhealthyTimeouts,
            cluster.KeepalivePoolSize,
            cluster.KeepalivePoolIdleTimeout,
            cluster.KeepalivePoolRequests,
            cluster.WarmUpEnabled,
            cluster.WarmUpSeconds,
            cluster.WarmUpMinWeightPercent,
            cluster.TlsVerify,
            cluster.TlsClientCertBindingId,
            cluster.TlsClientCertificateBinding?.Name,
            !string.IsNullOrWhiteSpace(cluster.TlsCaCerts),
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
}
