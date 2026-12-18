using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class DeploymentService
{
    private async Task<Dictionary<Guid, DeploymentCounts>> GetCountsAsync(
        IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var applications = await db.GatewayApplications
            .Where(x => ids.Contains(x.DeploymentId)
                        && (!envContext.IsResolved || x.EnvironmentId == envContext.EnvironmentId))
            .GroupBy(x => x.DeploymentId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        var routes = await db.GatewayRoutes
            .Where(x => ids.Contains(x.DeploymentId)
                        && (!envContext.IsResolved || x.EnvironmentId == envContext.EnvironmentId))
            .GroupBy(x => x.DeploymentId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        var clusters = await db.GatewayUpstreamClusters
            .Where(x => ids.Contains(x.DeploymentId)
                        && (!envContext.IsResolved || x.EnvironmentId == envContext.EnvironmentId))
            .GroupBy(x => x.DeploymentId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        var capabilities = await db.DeploymentCapabilities
            .Where(x => ids.Contains(x.DeploymentId))
            .Select(x => new { x.DeploymentId, x.CardoAuthPresent })
            .ToDictionaryAsync(x => x.DeploymentId, x => x.CardoAuthPresent, cancellationToken);

        return ids.ToDictionary(
            x => x,
            x => new DeploymentCounts(
                applications.GetValueOrDefault(x),
                routes.GetValueOrDefault(x),
                clusters.GetValueOrDefault(x),
                capabilities.GetValueOrDefault(x)));
    }

    private static DeploymentSummary ToSummary(
        CardoDbContext db,
        GatewayDeployment deployment,
        DeploymentCounts counts)
        => new(
            deployment.Id,
            deployment.HostNodeId,
            deployment.HostNode?.Name,
            deployment.Name,
            deployment.AdminUrl,
            deployment.DataPlaneUrl,
            deployment.RegionLabel,
            deployment.Longitude,
            deployment.Latitude,
            deployment.ApisixVersion,
            deployment.PluginInventoryHash,
            deployment.PluginCatalogHash,
            deployment.PluginCatalogUpdatedAt,
            deployment.StreamSupported,
            deployment.StreamProbeError,
            deployment.StreamProbedAt,
            deployment.IdentityMode,
            deployment.Kind,
            deployment.CertificatePushEnabled,
            deployment.CardoAuthVersion,
            counts.CardoAuthPresent,
            GatewayCapabilityPolicy.For(deployment),
            deployment.UnsafePluginsEnabled,
            deployment.NativeResourcesEnabled,
            deployment.PluginInstallationsEnabled,
            deployment.AutoReconcileEnabled,
            deployment.AutoReconcileCooldownMinutes,
            deployment.LastAutoReconcileAt,
            deployment.LastHealthStatus,
            deployment.LastHealthLatencyMs,
            deployment.LastHealthError,
            deployment.LastHealthAt,
            deployment.TargetReleaseId,
            deployment.AppliedReleaseId,
            deployment.SortOrder,
            counts.Applications,
            counts.Routes,
            counts.Clusters,
            deployment.Credential is { } credential
                ? new CredentialSummary(
                    credential.AdminKeyFingerprint,
                    credential.ViewerKeyFingerprint,
                    credential.UpdatedAt)
                : null,
            deployment.CreatedAt,
            deployment.UpdatedAt,
            RowVersion.Read(db, deployment),
            deployment.SourceAppDeploymentId);

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_deployment",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);

    private sealed record DeploymentCounts(
        int Applications,
        int Routes,
        int Clusters,
        bool? CardoAuthPresent);

    private static readonly DeploymentCounts EmptyCounts = new(0, 0, 0, null);
}
