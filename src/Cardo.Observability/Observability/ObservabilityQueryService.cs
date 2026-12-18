using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Alerts;
using Cardo.Observability.Contracts;
using Cardo.Observability.Infrastructure;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Observability;

/// <summary>网关观测概览与趋势；读取低基数 rollup、健康状态与告警，不读原始日志。</summary>
public sealed class ObservabilityQueryService(
    CardoDbContext db,
    IEnvironmentContext envContext,
    AgentOfflineReader agentOffline,
    IOptions<GatewayMetricsOptions> metrics,
    IOptions<GatewayLogStoreOptions> logStore,
    IConfiguration configuration,
    IClock clock)
{
    private readonly GatewayMetricsOptions _metrics = metrics.Value;
    private readonly GatewayLogStoreOptions _logStore = logStore.Value;

    public async Task<ObservabilityOverview> GetOverviewAsync(CancellationToken cancellationToken)
    {
        var deploymentsQuery = db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null);
        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            var envId = envContext.EnvironmentId;
            deploymentsQuery = deploymentsQuery.Where(x =>
                db.GatewayEnvironmentGrants.Any(g => g.DeploymentId == x.Id && g.EnvironmentId == envId));
        }

        var deployments = await deploymentsQuery
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        var rollups = await db.GatewayMetricRollups
            .AsNoTracking()
            .Where(x => x.BucketAt >= now.AddMinutes(-5) && x.BucketAt <= now)
            .ToListAsync(cancellationToken);

        var openAlerts = await db.PlatformAlertEvents
            .AsNoTracking()
            .Where(x => x.State == PlatformAlertStates.Firing)
            .ToListAsync(cancellationToken);

        var certificatesQuery = db.Certificates
            .AsNoTracking()
            .Include(x => x.AcmeIssuer)
            .AsQueryable();
        var bindingsQuery = db.GatewayCertificateBindings
            .AsNoTracking()
            .Include(x => x.Deployment)
            .Where(x => (x.Status == CertificateBindingStatuses.Failed
                         || x.Status == CertificateBindingStatuses.Blocked)
                        && x.Deployment != null
                        && x.Deployment.DeletedAt == null);
        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            var envId = envContext.EnvironmentId;
            certificatesQuery = certificatesQuery.Where(x => x.EnvironmentId == envId);
            bindingsQuery = bindingsQuery.Where(x => x.EnvironmentId == envId);
        }

        var certificates = await certificatesQuery.ToListAsync(cancellationToken);
        var certificateBindings = await bindingsQuery.ToListAsync(cancellationToken);

        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            var visibleDeploymentIds = deployments.Select(x => x.Id.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var visibleCertIds = certificates.Select(x => x.Id.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            openAlerts = openAlerts
                .Where(x => (x.SubjectType != "gateway" || visibleDeploymentIds.Contains(x.SubjectId))
                            && (x.SubjectType != "certificate" || visibleCertIds.Contains(x.SubjectId)))
                .ToList();
        }

        var offlineSeconds = configuration.GetValue<int?>("Server:Agents:OfflineAfterSeconds") ?? 45;
        var offlineAgents = await agentOffline.ListAsync(offlineSeconds, cancellationToken);

        var alertsByDeployment = openAlerts
            .Where(x => x.SubjectType == "gateway")
            .GroupBy(x => x.SubjectId)
            .ToDictionary(x => x.Key, x => x.Count(), StringComparer.Ordinal);

        var items = deployments.Select(deployment =>
        {
            var gatewayRollups = rollups
                .Where(x => x.DeploymentId == deployment.Id && x.ScrapeOk)
                .ToList();
            var metricsRead = _metrics.Enabled
                              && deployment.Kind == GatewayKinds.Managed
                              && gatewayRollups.Count > 0;
            var requests = gatewayRollups.Sum(x => x.Requests);
            var denied = gatewayRollups.Sum(x => x.Denied);

            return new GatewayObservabilityItem(
                deployment.Id,
                deployment.Name,
                deployment.Kind,
                deployment.LastHealthStatus,
                deployment.LastHealthAt,
                metricsRead,
                _logStore.Enabled,
                requests,
                denied,
                requests == 0 ? 0 : Math.Round(denied / (double)requests, 4),
                gatewayRollups.Sum(x => x.RedisUnavailable),
                gatewayRollups.Sum(x => x.IdpUnavailable),
                gatewayRollups.Sum(x => x.RefreshFail),
                gatewayRollups.Sum(x => x.BreakerOpen),
                alertsByDeployment.GetValueOrDefault(deployment.Id.ToString()));
        }).ToList();

        var certificatesAttention = certificates.Count(x =>
                                        CertificateAlertRules.Evaluate(x, now) is not null)
                                    + certificateBindings.Count;

        var counts = new ObservabilityCounts(
            items.Count,
            items.Count(x => x.HealthStatus == DeploymentHealthStatuses.Healthy),
            items.Count(x => x.MetricsRead),
            openAlerts.Count(x => x.Severity == PlatformAlertSeverities.Critical),
            openAlerts.Count(x => x.Severity == PlatformAlertSeverities.Warning),
            certificatesAttention,
            offlineAgents.Count);

        return new ObservabilityOverview(
            counts,
            items,
            openAlerts
                .OrderByDescending(x => x.Severity == PlatformAlertSeverities.Critical)
                .ThenByDescending(x => x.StartedAt)
                .Take(10)
                .Select(PlatformAlertStore.ToResponse)
                .ToList());
    }

    public async Task<GatewaySeriesResponse> GetSeriesAsync(
        Guid deploymentId,
        int hours,
        Guid? instanceId,
        CancellationToken cancellationToken)
    {
        if (envContext.IsResolved
            && !envContext.IsPlatformAdmin
            && !await db.GatewayEnvironmentGrants.AnyAsync(
                g => g.DeploymentId == deploymentId && g.EnvironmentId == envContext.EnvironmentId,
                cancellationToken))
        {
            throw BusinessErrorException.NotFound("网关部署");
        }
        hours = Math.Clamp(hours, 1, 168);
        var now = clock.UtcNow;
        var from = now.AddHours(-hours);

        var raw = await db.GatewayMetricRollups
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId
                        && x.ScrapeOk
                        && (instanceId == null || x.InstanceId == instanceId)
                        && x.BucketAt >= from
                        && x.BucketAt <= now)
            .Select(x => new
            {
                x.BucketAt,
                x.Requests,
                x.Allowed,
                x.Denied,
                x.RedisUnavailable,
                x.IdpUnavailable,
                x.RefreshFail,
                x.BreakerOpen,
            })
            .ToListAsync(cancellationToken);

        // 一个部署可能有多个实例；序列按分钟聚合，避免同一时间点出现多条。
        var rows = raw
            .GroupBy(x => x.BucketAt)
            .OrderBy(x => x.Key)
            .Select(group => new GatewaySeriesPoint(
                group.Key,
                group.Sum(x => x.Requests),
                group.Sum(x => x.Allowed),
                group.Sum(x => x.Denied),
                group.Sum(x => x.RedisUnavailable),
                group.Sum(x => x.IdpUnavailable),
                group.Sum(x => x.RefreshFail),
                group.Sum(x => x.BreakerOpen)))
            .ToList();

        return new GatewaySeriesResponse(deploymentId, rows);
    }
}
