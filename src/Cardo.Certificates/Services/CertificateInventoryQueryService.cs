using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Contracts;
using Cardo.Certificates.Models;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Http;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Certificates.Services;

/// <summary>证书中心读模型：跨目标列表、摘要与附件视图。</summary>
public sealed class CertificateInventoryQueryService(
    CardoDbContext db,
    IEnumerable<ICertificateTarget> targets,
    IEnvironmentContext envContext,
    IClock clock)
{
    public async Task<PagedResponse<CertificateResponse>> ListAsync(
        string? sourceFilter,
        string? statusFilter,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        var data = db.Certificates
            .Include(x => x.AcmeIssuer)
            .Where(x => x.EnvironmentId == envContext.EnvironmentId)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(sourceFilter))
        {
            data = data.Where(x => x.Source == sourceFilter);
        }

        if (query.NormalizedSearch is { } search)
        {
            data = data.Where(x => EF.Functions.ILike(x.Name, $"%{search}%"));
        }

        var certificates = await data
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var activeOrders = await LoadActiveOrdersAsync(
            certificates.Select(x => x.Id).ToList(),
            cancellationToken);
        var now = clock.UtcNow;

        var rows = certificates
            .Select(certificate => new
            {
                Certificate = certificate,
                Status = CertificateLifecycle.EffectiveStatus(certificate, now),
                Order = activeOrders.GetValueOrDefault(certificate.Id),
            })
            .Where(row => MatchesStatusFilter(row.Certificate, row.Status, row.Order, statusFilter))
            .ToList();

        var pageRows = rows
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToList();

        var bindings = await LoadBindingsAsync(
            pageRows.Select(x => x.Certificate.Id).ToList(),
            cancellationToken);

        var items = pageRows
            .Select(row => CertificateResponseMapper.ToResponse(
                db,
                row.Certificate,
                row.Order,
                now,
                bindings.GetValueOrDefault(row.Certificate.Id) ?? []))
            .ToList();

        return new PagedResponse<CertificateResponse>(items, rows.Count);
    }

    public async Task<CertificateSummaryResponse> GetSummaryAsync(
        CancellationToken cancellationToken)
    {
        var certificates = await db.Certificates
            .Include(x => x.AcmeIssuer)
            .AsNoTracking()
            .Where(x => x.EnvironmentId == envContext.EnvironmentId)
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        var statuses = certificates
            .Select(x => CertificateLifecycle.EffectiveStatus(x, now))
            .ToList();

        var activeOrderCertificates = await LoadActiveOrdersAsync(
            certificates.Select(x => x.Id).ToList(),
            cancellationToken);

        var bindingTotal = 0;
        var bindingFailed = 0;
        var bindingBlocked = 0;

        foreach (var target in targets)
        {
            var summary = await target.GetSummaryAsync(cancellationToken);
            bindingTotal += summary.Total;
            bindingFailed += summary.Failed;
            bindingBlocked += summary.Blocked;
        }

        var expiring = statuses.Count(x => x == CertificateStatuses.Expiring);
        var expired = statuses.Count(x => x == CertificateStatuses.Expired);
        var failed = statuses.Count(x => x == CertificateStatuses.Failed);

        return new CertificateSummaryResponse(
            certificates.Count,
            expiring + expired + failed,
            expiring,
            expired,
            failed,
            certificates.Count(x => CertificateLifecycle.IsIssuanceInProgress(x.Status)
                                    || activeOrderCertificates.ContainsKey(x.Id)),
            bindingTotal,
            bindingFailed,
            bindingBlocked);
    }

    public async Task<IReadOnlyList<CertificateBindingSummary>> GetBindingsAsync(
        Guid certificateId,
        CancellationToken cancellationToken)
    {
        var exists = await db.Certificates
            .AsNoTracking()
            .AnyAsync(x => x.Id == certificateId && x.EnvironmentId == envContext.EnvironmentId, cancellationToken);
        if (!exists)
        {
            throw BusinessErrorException.NotFound("证书");
        }

        var bindings = await LoadBindingsAsync([certificateId], cancellationToken);
        return (bindings.GetValueOrDefault(certificateId) ?? [])
            .Select(x => new CertificateBindingSummary(
                x.BindingId,
                x.TargetId,
                x.TargetName,
                x.Usage,
                x.Status,
                x.MaterialVersion,
                x.AppliedMaterialVersion,
                x.LastError,
                x.UpdatedAt))
            .ToList();
    }

    private async Task<Dictionary<Guid, IReadOnlyList<CertificateTargetBindingInfo>>> LoadBindingsAsync(
        IReadOnlyCollection<Guid> certificateIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, IReadOnlyList<CertificateTargetBindingInfo>>();

        if (certificateIds.Count == 0)
        {
            return result;
        }

        foreach (var target in targets)
        {
            var map = await target.ListBindingsAsync(certificateIds, cancellationToken);

            foreach (var (certificateId, bindings) in map)
            {
                result[certificateId] = bindings;
            }
        }

        return result;
    }

    private async Task<Dictionary<Guid, CertificateOrder>> LoadActiveOrdersAsync(
        IReadOnlyCollection<Guid> certificateIds,
        CancellationToken cancellationToken)
    {
        if (certificateIds.Count == 0)
        {
            return [];
        }

        var orders = await db.CertificateOrders
            .AsNoTracking()
            .Where(x => certificateIds.Contains(x.CertificateId)
                        && (x.Status == CertificateOrderStatuses.Pending
                            || x.Status == CertificateOrderStatuses.Ready
                            || x.Status == CertificateOrderStatuses.Processing
                            || x.Status == CertificateOrderStatuses.Valid))
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        var result = new Dictionary<Guid, CertificateOrder>();

        foreach (var order in orders)
        {
            result.TryAdd(order.CertificateId, order);
        }

        return result;
    }

    private static bool MatchesStatusFilter(
        Certificate certificate,
        string effectiveStatus,
        CertificateOrder? order,
        string? statusFilter)
    {
        if (string.IsNullOrWhiteSpace(statusFilter) || statusFilter == "all")
        {
            return true;
        }

        if (statusFilter == "attention")
        {
            return CertificateLifecycle.NeedsAttention(effectiveStatus);
        }

        if (statusFilter == "issuing")
        {
            return CertificateLifecycle.IsIssuanceInProgress(certificate.Status) || order is not null;
        }

        return effectiveStatus == statusFilter;
    }
}
