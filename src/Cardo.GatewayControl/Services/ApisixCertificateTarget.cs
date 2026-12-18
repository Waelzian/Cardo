using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 证书中心在 APISIX 网关上的推送目标：把绑定映射为网关系统发布，
/// 推送失败只记录在绑定上，不回退证书本身的签发状态。
/// </summary>
public sealed class ApisixCertificateTarget(
    CardoDbContext db,
    GatewayCertificatePushService push,
    IEnvironmentContext envContext,
    IClock clock,
    ILogger<ApisixCertificateTarget> logger) : ICertificateTarget
{
    public string TargetType => "gateway";

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<CertificateTargetBindingInfo>>> ListBindingsAsync(
        IReadOnlyCollection<Guid> certificateIds,
        CancellationToken cancellationToken)
    {
        if (certificateIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<CertificateTargetBindingInfo>>();
        }

        var rows = await db.GatewayCertificateBindings
            .Include(x => x.Deployment)
            .AsNoTracking()
            .Where(x => certificateIds.Contains(x.CertificateId)
                        && x.Deployment != null
                        && x.Deployment.DeletedAt == null)
            .OrderBy(x => x.Deployment!.Name)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.CertificateId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<CertificateTargetBindingInfo>)group
                    .Select(x => new CertificateTargetBindingInfo(
                        x.Id,
                        x.DeploymentId,
                        x.Deployment?.Name ?? x.DeploymentId.ToString(),
                        x.Usage,
                        x.Status,
                        x.MaterialVersion,
                        x.AppliedMaterialVersion,
                        x.LastError,
                        x.UpdatedAt))
                    .ToList());
    }

    public async Task<CertificateTargetSummary> GetSummaryAsync(CancellationToken cancellationToken)
    {
        var rows = await db.GatewayCertificateBindings
            .Include(x => x.Deployment)
            .AsNoTracking()
            .Where(x => x.Deployment != null
                        && x.Deployment.DeletedAt == null
                        && (!envContext.IsResolved || x.EnvironmentId == envContext.EnvironmentId))
            .Select(x => new { x.Usage, x.Status })
            .ToListAsync(cancellationToken);

        return new CertificateTargetSummary(
            rows.Count,
            rows.Count(x => x.Usage == CertificateUsages.Server),
            rows.Count(x => x.Usage == CertificateUsages.Client),
            rows.Count(x => x.Status == CertificateBindingStatuses.Failed),
            rows.Count(x => x.Status == CertificateBindingStatuses.Blocked));
    }

    public async Task OnIssuedAsync(
        Guid certificateId,
        int materialVersion,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayCertificateBindings
            .Include(x => x.Deployment)
            .Where(x => x.CertificateId == certificateId)
            .ToListAsync(cancellationToken);

        foreach (var binding in rows)
        {
            if (binding.Deployment is null || binding.Deployment.DeletedAt is not null)
            {
                continue;
            }

            binding.MaterialVersion = materialVersion;
            binding.UpdatedAt = clock.UtcNow;

            if (!binding.Deployment.CertificatePushEnabled)
            {
                binding.Status = CertificateBindingStatuses.Blocked;
                binding.LastError = "该网关未开启证书推送；ACME 证书绑定不会下发。";
                await db.SaveChangesAsync(cancellationToken);
                continue;
            }

            await db.SaveChangesAsync(cancellationToken);

            if (binding.SyncReleaseId is not null
                || binding.Status == CertificateBindingStatuses.Syncing)
            {
                // 旧系统发布仍在途：不并发推送；状态回写会发现材料版本变化并转入 Pending 重试。
                continue;
            }

            try
            {
                await push.PushAsync(binding.Id, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                binding.Status = CertificateBindingStatuses.Failed;
                binding.LastError = Truncate(ex.Message);
                binding.UpdatedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);

                logger.LogWarning(
                    ex,
                    "证书 {CertificateId} 的绑定 {BindingId} 系统推送失败。",
                    certificateId,
                    binding.Id);
            }
        }
    }

    public async Task OnMaterialChangedAsync(
        Guid certificateId,
        int materialVersion,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await GatewayLocking.LockConfigurationAsync(db, cancellationToken);

        await db.GatewayCertificateBindings
            .Where(x => x.CertificateId == certificateId
                        && x.Status != CertificateBindingStatuses.Syncing)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.MaterialVersion, materialVersion)
                    .SetProperty(x => x.Status, CertificateBindingStatuses.Pending)
                    .SetProperty(x => x.LastError, (string?)null)
                    .SetProperty(x => x.UpdatedAt, now),
                cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private static string Truncate(string value)
        => value.Length <= 1000 ? value : value[..1000];
}
