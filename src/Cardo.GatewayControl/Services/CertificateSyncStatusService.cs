using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 证书系统发布终态回写：只有 release 收敛后才把证书置 issued；
/// 失败/阻断/回滚/取消置 sync_failed，由 CertificateSyncRetryService 重试。
/// </summary>
public sealed class CertificateSyncStatusService(
    CardoDbContext db,
    IClock clock,
    ILogger<CertificateSyncStatusService> logger)
{
    public async Task<int> ApplyOutcomesAsync(CancellationToken cancellationToken)
    {
        var certificates = await db.GatewayCertificates
            .Where(x => x.SyncReleaseId != null)
            .ToListAsync(cancellationToken);

        if (certificates.Count == 0)
        {
            return 0;
        }

        var releaseIds = certificates
            .Select(x => x.SyncReleaseId!.Value)
            .Distinct()
            .ToList();

        var releases = await db.GatewayReleases
            .Where(x => releaseIds.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.Status,
                x.FailureSummary,
                x.CompletedAt,
            })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var updated = 0;

        foreach (var certificate in certificates)
        {
            if (!releases.TryGetValue(certificate.SyncReleaseId!.Value, out var release)
                || !ReleaseStatuses.IsTerminal(release.Status))
            {
                continue;
            }

            var now = clock.UtcNow;

            if (release.Status == ReleaseStatuses.Converged)
            {
                await db.GatewayCertificates
                    .Where(x => x.Id == certificate.Id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.Status, CertificateStatuses.Issued)
                            .SetProperty(x => x.LastError, (string?)null)
                            .SetProperty(x => x.SyncReleaseId, (Guid?)null)
                            .SetProperty(x => x.UpdatedAt, now),
                        cancellationToken);
            }
            else
            {
                var error = string.IsNullOrWhiteSpace(release.FailureSummary)
                    ? $"证书系统发布 {release.Id} 未收敛（{release.Status}）。"
                    : release.FailureSummary!;

                await db.GatewayCertificates
                    .Where(x => x.Id == certificate.Id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.Status, CertificateStatuses.SyncFailed)
                            .SetProperty(x => x.LastError, Truncate(error))
                            .SetProperty(x => x.SyncReleaseId, (Guid?)null)
                            .SetProperty(x => x.UpdatedAt, now),
                        cancellationToken);

                logger.LogWarning(
                    "证书 {CertificateId} 的系统发布 {ReleaseId} 未收敛：{Status}。",
                    certificate.Id,
                    release.Id,
                    release.Status);
            }

            updated++;
        }

        return updated;
    }

    private static string Truncate(string value)
        => value.Length <= 1000 ? value : value[..1000];
}
