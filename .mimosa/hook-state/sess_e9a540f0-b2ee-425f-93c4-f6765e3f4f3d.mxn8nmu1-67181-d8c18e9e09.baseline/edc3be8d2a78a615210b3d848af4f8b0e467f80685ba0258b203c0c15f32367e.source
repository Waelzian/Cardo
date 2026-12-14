using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 网关 TLS 绑定：把平台证书挂到当前部署，维护 SNI、用途、TLS 协议与客户端 CA。
/// 证书材料与签发归证书中心；本服务只负责 APISIX ssl 对象语义与发布时机。
/// </summary>
public sealed class GatewayCertificateBindingService(
    CardoDbContext db,
    DeploymentService deployments,
    ICertificateQuery certificates,
    GatewayCertificateBindingUsageService usage,
    GatewayCertificatePushService push,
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
            .Where(x => x.DeploymentId == deploymentId);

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
            .Where(x => x.DeploymentId == deploymentId)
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

    public async Task<CertificateBindingResponse> CreateAsync(
        Guid deploymentId,
        CertificateBindingUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var certificate = await certificates.FindAsync(request.CertificateId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("证书");

        var values = CertificateBindingRules.Validate(request);
        var name = string.IsNullOrWhiteSpace(request.Name)
            ? certificate.Name
            : GatewayValidation.RequiredText(request.Name, 100, "绑定名称");

        if (certificate.Source == CertificateSources.Manual && certificate.MaterialVersion <= 0)
        {
            throw BusinessErrorException.Conflict(
                "certificate_without_material",
                "该证书没有可用材料，不能绑定。");
        }

        if (certificate.Source == CertificateSources.Acme
            && !deployment.CertificatePushEnabled)
        {
            throw BusinessErrorException.Conflict(
                "certificate_push_disabled",
                "该网关未开启证书推送，不能绑定 ACME 证书；手工证书仍可使用。");
        }

        await EnsureNameAvailableAsync(deploymentId, null, name, cancellationToken);

        if (values.Usage == CertificateUsages.Server)
        {
            await EnsureSnisAvailableAsync(deploymentId, null, values.Snis, cancellationToken);
        }

        var now = clock.UtcNow;
        var binding = new GatewayCertificateBinding
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            CertificateId = certificate.Id,
            Name = name,
            Usage = values.Usage,
            Snis = [.. values.Snis],
            SslProtocols = [.. values.SslProtocols],
            ClientCa = values.ClientCa,
            ClientDepth = values.ClientDepth,
            MaterialVersion = certificate.MaterialVersion,
            Status = CertificateBindingStatuses.Pending,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        db.GatewayCertificateBindings.Add(binding);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_certificate_binding", "该部署下已存在同名或同证书同用途的绑定。");
        }

        await WriteAuditAsync("gateway.certificate_binding.created", binding.Id, actor, cancellationToken);

        if (certificate.Source == CertificateSources.Acme
            && certificate.Status is CertificateStatuses.Issued or CertificateStatuses.Expiring)
        {
            await TryPushAsync(binding, cancellationToken);
        }

        return await GetAsync(binding.Id, cancellationToken);
    }

    public async Task<CertificateBindingResponse> UpdateAsync(
        Guid id,
        UpdateCertificateBindingRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var binding = await FindAsync(id, cancellationToken);
        var deployment = await deployments.FindAsync(binding.DeploymentId, cancellationToken);

        if (binding.Status == CertificateBindingStatuses.Syncing)
        {
            throw BusinessErrorException.Conflict(
                "binding_sync_in_progress",
                "该证书绑定正在系统发布，请等待收敛后再修改。");
        }

        var certificate = await certificates.FindAsync(binding.CertificateId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("证书");

        if (certificate.Source == CertificateSources.Acme
            && !deployment.CertificatePushEnabled)
        {
            throw BusinessErrorException.Conflict(
                "certificate_push_disabled",
                "该网关未开启证书推送，不能修改 ACME 证书绑定。");
        }

        var values = CertificateBindingRules.Validate(request.Binding);
        var name = string.IsNullOrWhiteSpace(request.Binding.Name)
            ? binding.Name
            : GatewayValidation.RequiredText(request.Binding.Name, 100, "绑定名称");

        Cardo.Certificates.Infrastructure.CertificateRowVersion.Apply(db, binding, request.Version);
        await EnsureNameAvailableAsync(binding.DeploymentId, id, name, cancellationToken);
        await usage.EnsureUpdateAllowedAsync(binding, values.Snis, values.Usage, cancellationToken);

        if (values.Usage == CertificateUsages.Server)
        {
            await EnsureSnisAvailableAsync(binding.DeploymentId, id, values.Snis, cancellationToken);
        }

        binding.Name = name;
        binding.Usage = values.Usage;
        binding.Snis = [.. values.Snis];
        binding.SslProtocols = [.. values.SslProtocols];
        binding.ClientCa = values.ClientCa;
        binding.ClientDepth = values.ClientDepth;
        binding.Status = CertificateBindingStatuses.Pending;
        binding.LastError = null;
        binding.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Cardo.Certificates.Infrastructure.CertificateRowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_certificate_binding", "该部署下已存在同名或同证书同用途的绑定。");
        }

        await WriteAuditAsync("gateway.certificate_binding.updated", binding.Id, actor, cancellationToken);

        if (certificate.Source == CertificateSources.Acme)
        {
            await TryPushAsync(binding, cancellationToken);
        }

        return await GetAsync(binding.Id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var binding = await FindAsync(id, cancellationToken);

        if (binding.Status == CertificateBindingStatuses.Syncing)
        {
            throw BusinessErrorException.Conflict(
                "binding_sync_in_progress",
                "该证书绑定正在系统发布，请等待收敛后再删除。");
        }

        var deployment = await deployments.FindAsync(binding.DeploymentId, cancellationToken);
        var certificate = await certificates.FindAsync(binding.CertificateId, cancellationToken);

        await usage.EnsureDeleteAllowedAsync(binding, cancellationToken);

        var needsSystemRemoval = certificate?.Source == CertificateSources.Acme
                                 && deployment.CertificatePushEnabled
                                 && binding.AppliedMaterialVersion > 0;

        // 先删本地再删远端：本地提交失败时线上 TLS 仍完整；反过来会出现
        // “远端已删、DB 仍 Applied”的线上不一致。远端清理失败会留下孤儿资源，
        // 后续发布快照差异或漂移处置可以回收。
        db.GatewayCertificateBindings.Remove(binding);
        await ResourcePatchCleanup.RemoveAsync(
            db,
            binding.DeploymentId,
            SnapshotResourceKinds.Ssl,
            binding.Id.ToString(),
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        if (needsSystemRemoval)
        {
            try
            {
                await push.RemoveAsync(binding.Id, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new BusinessErrorException(
                    502,
                    "certificate_remote_cleanup_failed",
                    $"证书绑定已从控制面删除，但数据面清理失败：{ex.Message}；将在下一次发布或漂移收敛时重试。");
            }
        }

        await WriteAuditAsync("gateway.certificate_binding.deleted", id, actor, cancellationToken);
    }

    public Task<CertificateBindingUsageResponse> GetUsageAsync(
        Guid id,
        CancellationToken cancellationToken)
        => usage.AnalyzeAsync(id, cancellationToken);

    internal async Task<GatewayCertificateBinding> FindAsync(
        Guid id,
        CancellationToken cancellationToken)
        => await db.GatewayCertificateBindings
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("证书绑定");

    private async Task TryPushAsync(
        GatewayCertificateBinding binding,
        CancellationToken cancellationToken)
    {
        try
        {
            await push.PushAsync(binding.Id, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            binding.Status = CertificateBindingStatuses.Failed;
            binding.LastError = ex.Message.Length <= 1000 ? ex.Message : ex.Message[..1000];
            binding.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task EnsureSnisAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        IReadOnlyList<string> snis,
        CancellationToken cancellationToken)
    {
        if (snis.Count == 0)
        {
            return;
        }

        var others = await db.GatewayCertificateBindings
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId
                        && x.Usage == CertificateUsages.Server
                        && (excludeId == null || x.Id != excludeId))
            .Select(x => new { x.Id, x.Name, x.Snis })
            .ToListAsync(cancellationToken);

        foreach (var sni in snis)
        {
            var conflict = others.FirstOrDefault(x =>
                x.Snis.Any(existing => CertificateCoverage.Intersects(existing, sni)));

            if (conflict is not null)
            {
                throw BusinessErrorException.Conflict(
                    "sni_conflict",
                    $"SNI {sni} 已被证书绑定 {conflict.Name} 使用；请编辑该绑定替换材料，或先删除旧绑定。");
            }
        }
    }

    private async Task EnsureNameAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayCertificateBindings.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_certificate_binding", "该部署下已存在同名证书绑定。");
        }
    }

    private CertificateBindingResponse ToResponse(
        GatewayCertificateBinding binding,
        CertificateDescriptor? certificate)
        => new(
            binding.Id,
            binding.DeploymentId,
            binding.CertificateId,
            certificate?.Name ?? binding.CertificateId.ToString(),
            certificate?.Source ?? CertificateSources.Manual,
            certificate?.Status ?? CertificateStatuses.Failed,
            certificate?.ExpiresAt,
            binding.Name,
            binding.Usage,
            binding.Snis,
            binding.SslProtocols,
            !string.IsNullOrWhiteSpace(binding.ClientCa),
            binding.ClientDepth,
            binding.MaterialVersion,
            binding.AppliedMaterialVersion,
            binding.Status,
            binding.SyncReleaseId,
            binding.LastError,
            binding.CreatedAt,
            binding.UpdatedAt,
            Cardo.Certificates.Infrastructure.CertificateRowVersion.Read(db, binding));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_certificate_binding",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
