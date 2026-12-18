using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 网关 TLS 绑定：把平台证书挂到当前部署，维护 SNI、用途、TLS 协议与客户端 CA。
/// 证书材料与签发归证书中心；本服务只负责 APISIX ssl 对象语义与发布时机。
/// </summary>
public sealed partial class GatewayCertificateBindingService(
    CardoDbContext db,
    DeploymentService deployments,
    GatewayGrantService grants,
    ICertificateQuery certificates,
    GatewayCertificateBindingUsageService usage,
    GatewayCertificatePushService push,
    IEnvironmentContext envContext,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<CertificateBindingResponse>> ListAsync(
        Guid deploymentId,
        string? usageFilter,
        string? statusFilter,
        string? sourceFilter,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var data = db.GatewayCertificateBindings
            .Where(x => x.DeploymentId == deploymentId && x.EnvironmentId == envContext.EnvironmentId);

        if (!string.IsNullOrWhiteSpace(usageFilter))
        {
            data = data.Where(x => x.Usage == usageFilter);
        }

        if (!string.IsNullOrWhiteSpace(statusFilter) && statusFilter != "all")
        {
            data = statusFilter == "attention"
                ? data.Where(x => x.Status == CertificateBindingStatuses.Failed
                                  || x.Status == CertificateBindingStatuses.Blocked)
                : data.Where(x => x.Status == statusFilter);
        }

        if (query.NormalizedSearch is { } search)
        {
            data = data.Where(x => EF.Functions.ILike(x.Name, $"%{search}%"));
        }

        var bindings = await data
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var descriptors = await certificates.FindManyAsync(
            bindings.Select(x => x.CertificateId).Distinct().ToList(),
            cancellationToken);

        if (!string.IsNullOrWhiteSpace(sourceFilter))
        {
            bindings = bindings
                .Where(x => descriptors.TryGetValue(x.CertificateId, out var descriptor)
                            && descriptor.Source == sourceFilter)
                .ToList();
        }

        var total = bindings.Count;
        var page = bindings
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .Select(x => ToResponse(x, descriptors.GetValueOrDefault(x.CertificateId)))
            .ToList();

        return new PagedResponse<CertificateBindingResponse>(page, total);
    }

    public async Task<CertificateBindingResponse> GetAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var binding = await FindAsync(id, cancellationToken);
        var descriptor = await certificates.FindAsync(binding.CertificateId, cancellationToken);
        return ToResponse(binding, descriptor);
    }

    public async Task<CertificateBindingSummaryResponse> GetSummaryAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var rows = await db.GatewayCertificateBindings
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId && x.EnvironmentId == envContext.EnvironmentId)
            .Select(x => new { x.Usage, x.Status })
            .ToListAsync(cancellationToken);

        return new CertificateBindingSummaryResponse(
            rows.Count,
            rows.Count(x => x.Usage == CertificateUsages.Server),
            rows.Count(x => x.Usage == CertificateUsages.Client),
            rows.Count(x => x.Status == CertificateBindingStatuses.Pending),
            rows.Count(x => x.Status == CertificateBindingStatuses.Syncing),
            rows.Count(x => x.Status == CertificateBindingStatuses.Applied),
            rows.Count(x => x.Status == CertificateBindingStatuses.Failed),
            rows.Count(x => x.Status == CertificateBindingStatuses.Blocked));
    }
}
