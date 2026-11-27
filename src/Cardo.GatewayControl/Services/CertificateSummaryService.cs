using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>证书页摘要：按有效状态做部署级全量统计，不受列表分页影响。</summary>
public sealed class CertificateSummaryService(
    CardoDbContext db,
    DeploymentService deployments,
    IClock clock)
{
    public async Task<CertificateSummaryResponse> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var certificates = await db.GatewayCertificates
            .Include(x => x.AcmeIssuer)
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        var statuses = certificates
            .Select(x => CertificateLifecycle.EffectiveStatus(x, now))
            .ToList();

        var activeOrderCertificates = await db.CertificateOrders
            .Where(x => x.Certificate!.DeploymentId == deploymentId
                        && (x.Status == CertificateOrderStatuses.Pending
                            || x.Status == CertificateOrderStatuses.Ready
                            || x.Status == CertificateOrderStatuses.Processing
                            || x.Status == CertificateOrderStatuses.Valid))
            .Select(x => x.CertificateId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var expiring = statuses.Count(x => x == CertificateStatuses.Expiring);
        var expired = statuses.Count(x => x == CertificateStatuses.Expired);
        var failed = statuses.Count(x => x == CertificateStatuses.Failed);
        var syncFailed = statuses.Count(x => x == CertificateStatuses.SyncFailed);
        var syncPending = statuses.Count(x => x == CertificateStatuses.SyncPending);

        return new CertificateSummaryResponse(
            certificates.Count,
            certificates.Count(x => x.Usage == CertificateUsages.Server),
            certificates.Count(x => x.Usage == CertificateUsages.Client),
            expiring + expired + failed + syncFailed,
            expiring,
            expired,
            failed,
            syncFailed,
            certificates.Count(x => CertificateLifecycle.IsIssuanceInProgress(x.Status)
                                    || activeOrderCertificates.Contains(x.Id)),
            syncPending);
    }
}
