using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>控制面板概览使用的网关摘要；只读聚合，不暴露配置细节。</summary>
public sealed class GatewayOverviewService(CardoDbContext db, IClock clock) : IGatewayOverviewProvider
{
    public async Task<GatewayOverview> GetAsync(CancellationToken cancellationToken)
    {
        var environments = await db.ControlEnvironments
            .CountAsync(x => x.DeletedAt == null, cancellationToken);

        var deployments = await db.GatewayDeployments
            .Include(x => x.Environment)
            .Where(x => x.DeletedAt == null)
            .OrderBy(x => x.Environment!.SortOrder)
            .ThenBy(x => x.SortOrder)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var openDrift = await db.DriftReports
            .Where(x => x.Status == DriftReportStatuses.Open)
            .Select(x => x.DeploymentId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var certificates = await db.GatewayCertificates
            .Include(x => x.AcmeIssuer)
            .AsNoTracking()
            .Where(x => x.Deployment != null && x.Deployment.DeletedAt == null)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        var certificateStatuses = certificates
            .Select(x => CertificateLifecycle.EffectiveStatus(x, now))
            .ToList();
        var certificatesExpiring = certificateStatuses.Count(x => x == CertificateStatuses.Expiring);
        var certificatesExpired = certificateStatuses.Count(x => x == CertificateStatuses.Expired);

        var appliedIds = deployments
            .Where(x => x.AppliedReleaseId is not null)
            .Select(x => x.AppliedReleaseId!.Value)
            .ToList();

        var appliedReleases = await db.GatewayReleases
            .Where(x => appliedIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Status, x.Version })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var driftSet = openDrift.ToHashSet();
        var items = deployments
            .Take(12)
            .Select(deployment =>
            {
                var applied = deployment.AppliedReleaseId is { } id
                    ? appliedReleases.GetValueOrDefault(id)
                    : null;

                return new GatewayDeploymentOverview(
                    deployment.Id,
                    deployment.Name,
                    deployment.Environment?.Name ?? string.Empty,
                    deployment.LastHealthStatus,
                    applied?.Status,
                    applied?.Version,
                    driftSet.Contains(deployment.Id));
            })
            .ToList();

        return new GatewayOverview(
            environments,
            deployments.Count,
            deployments.Count(x => x.LastHealthStatus == DeploymentHealthStatuses.Healthy),
            deployments.Count(x => x.LastHealthStatus is DeploymentHealthStatuses.Unreachable or DeploymentHealthStatuses.Unauthorized),
            driftSet.Count,
            certificatesExpiring,
            certificatesExpired,
            items);
    }
}
