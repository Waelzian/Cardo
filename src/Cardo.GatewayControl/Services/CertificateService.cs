using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署级证书。manual 证书随草稿发布；acme 证书由系统写入并标记 system_managed，
/// 用户只读域名、签发配置、续期与状态。私钥只回显指纹，永不回显明文。
/// </summary>
public sealed class CertificateService(
    CardoDbContext db,
    DeploymentService deployments,
    GatewaySecretProtector protector,
    Background.AcmeIssuanceQueue issuanceQueue,
    CertificateUsageService usage,
    CertificateIssuerService issuerService,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<CertificateResponse>> ListAsync(
        Guid deploymentId,
        string? usageFilter,
        string? sourceFilter,
        string? statusFilter,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var data = db.GatewayCertificates
            .Include(x => x.AcmeIssuer)
            .Where(x => x.DeploymentId == deploymentId);

        if (!string.IsNullOrWhiteSpace(usageFilter))
        {
            data = data.Where(x => x.Usage == usageFilter);
        }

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

        var orders = await LoadActiveOrdersAsync(
            certificates.Select(x => x.Id).ToList(),
            cancellationToken);
        var now = clock.UtcNow;

        var rows = certificates
            .Select(certificate => new
            {
                Certificate = certificate,
                Status = CertificateLifecycle.EffectiveStatus(certificate, now),
                Order = orders.GetValueOrDefault(certificate.Id),
            })
            .Where(row => MatchesStatusFilter(row.Certificate, row.Status, row.Order, statusFilter))
            .ToList();

        var items = rows
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .Select(row => ToResponse(row.Certificate, now, row.Order))
            .ToList();

        return new PagedResponse<CertificateResponse>(items, rows.Count);
    }

    public async Task<CertificateResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);
        var order = await FindActiveOrderAsync(id, cancellationToken);
        return ToResponse(certificate, clock.UtcNow, order);
    }

    public async Task<CertificateResponse> CreateAsync(
        Guid deploymentId,
        CertificateUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var values = CertificateRules.Validate(request, isCreate: true);

        if (values.Source == CertificateSources.Acme)
        {
            GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.CertificatePush);
        }
        await EnsureNameAvailableAsync(deploymentId, null, values.Name, cancellationToken);
        await ValidateIssuerAsync(values, cancellationToken);

        if (values.Usage == CertificateUsages.Server)
        {
            await EnsureSnisAvailableAsync(
                deploymentId,
                null,
                values.Source == CertificateSources.Acme ? values.AcmeDomains : values.Snis,
                cancellationToken);
        }

        var now = clock.UtcNow;
        var certificate = new GatewayCertificate
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Source = values.Source,
            SystemManaged = values.Source == CertificateSources.Acme,
            Status = values.Source == CertificateSources.Acme
                ? CertificateStatuses.Pending
                : CertificateStatuses.Issued,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        Apply(certificate, values, now);
        db.GatewayCertificates.Add(certificate);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_certificate", "该部署下已存在同名证书。");
        }

        await WriteAuditAsync("gateway.certificate.created", certificate.Id, actor, cancellationToken);

        if (certificate.Source == CertificateSources.Acme)
        {
            issuanceQueue.Enqueue(certificate.Id);
        }

        return await GetAsync(certificate.Id, cancellationToken);
    }

    public async Task<CertificateResponse> UpdateAsync(
        Guid id,
        UpdateCertificateRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);
        await deployments.FindAsync(certificate.DeploymentId, cancellationToken);
        RowVersion.Apply(db, certificate, request.Version);

        if (request.Certificate.Source is { } source
            && source != certificate.Source)
        {
            throw BusinessErrorException.Invalid("source_immutable", "证书来源创建后不可更改。");
        }

        if (certificate.SystemManaged)
        {
            // ACME 证书的材料与域名由系统写入；用户只能调整名称、自动续期与签发配置。
            var name = GatewayValidation.RequiredText(request.Certificate.Name, 100, "证书名称");

            if (request.Certificate.AcmeIssuerId is not { } issuerId)
            {
                throw BusinessErrorException.Invalid("missing_issuer", "ACME 证书必须选择签发配置。");
            }

            var issuer = await db.CertificateIssuers
                             .FirstOrDefaultAsync(x => x.Id == issuerId, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("证书签发配置");

            if (!issuer.Enabled)
            {
                throw BusinessErrorException.Invalid("issuer_disabled", "证书签发配置已停用。");
            }

            if (certificate.AcmeIssuerId != issuerId)
            {
                // 改绑前确认没有进行中订单，且新签发配置能承接现有域名。
                var hasActiveOrder = await db.CertificateOrders.AnyAsync(
                    x => x.CertificateId == id
                         && (x.Status == CertificateOrderStatuses.Pending
                             || x.Status == CertificateOrderStatuses.Ready
                             || x.Status == CertificateOrderStatuses.Processing
                             || x.Status == CertificateOrderStatuses.Valid),
                    cancellationToken);

                if (hasActiveOrder)
                {
                    throw BusinessErrorException.Conflict(
                        "order_in_progress",
                        "该证书有进行中的 ACME 订单，暂不能改绑签发配置。");
                }

                await issuerService.EnsureDomainsResolvableAsync(
                    issuer,
                    certificate.AcmeDomains,
                    cancellationToken);
            }

            await EnsureNameAvailableAsync(certificate.DeploymentId, id, name, cancellationToken);
            certificate.Name = name;
            certificate.AcmeIssuerId = issuerId;
            certificate.AutoRenew = request.Certificate.AutoRenew;
            certificate.UpdatedAt = clock.UtcNow;
        }
        else
        {
            var values = CertificateRules.Validate(request.Certificate, isCreate: false);
            await EnsureNameAvailableAsync(certificate.DeploymentId, id, values.Name, cancellationToken);
            await ValidateIssuerAsync(values, cancellationToken);
            await usage.EnsureUpdateAllowedAsync(certificate, values.Snis, values.Usage, cancellationToken);

            if (values.Usage == CertificateUsages.Server)
            {
                await EnsureSnisAvailableAsync(
                    certificate.DeploymentId,
                    id,
                    values.Snis,
                    cancellationToken);
            }

            Apply(certificate, values, clock.UtcNow);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_certificate", "该部署下已存在同名证书。");
        }

        await WriteAuditAsync("gateway.certificate.updated", certificate.Id, actor, cancellationToken);
        var order = await FindActiveOrderAsync(id, cancellationToken);
        return ToResponse(certificate, clock.UtcNow, order);
    }

    public async Task<CertificateResponse> RenewAsync(
        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);

        if (certificate.Source != CertificateSources.Acme || certificate.AcmeIssuerId is null)
        {
            throw BusinessErrorException.Invalid(
                "not_acme_certificate",
                "只有 ACME 证书可以立即续期。");
        }

        var deploymentActive = await db.GatewayDeployments.AnyAsync(
            x => x.Id == certificate.DeploymentId && x.DeletedAt == null,
            cancellationToken);

        if (!deploymentActive)
        {
            throw BusinessErrorException.Conflict("deployment_offline", "网关实例已下线，不能续期证书。");
        }

        var deployment = await deployments.FindAsync(certificate.DeploymentId, cancellationToken);
        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.CertificatePush);

        var order = await FindActiveOrderAsync(id, cancellationToken);

        if (order is not null || CertificateLifecycle.IsIssuanceInProgress(certificate.Status))
        {
            throw BusinessErrorException.Conflict("issuance_in_progress", "该证书正在签发，不能重复提交。");
        }

        if (certificate.AcmeIssuer is null || !certificate.AcmeIssuer.Enabled)
        {
            throw BusinessErrorException.Invalid("issuer_disabled", "证书签发配置已停用。");
        }

        issuanceQueue.Enqueue(id, renewal: true);
        await WriteAuditAsync("gateway.certificate.renew_requested", id, actor, cancellationToken);
        return ToResponse(certificate, clock.UtcNow, order);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);
        await deployments.FindAsync(certificate.DeploymentId, cancellationToken);
        await usage.EnsureDeleteAllowedAsync(certificate, cancellationToken);

        db.GatewayCertificates.Remove(certificate);
        await ResourcePatchCleanup.RemoveAsync(
            db,
            certificate.DeploymentId,
            SnapshotResourceKinds.Ssl,
            certificate.Id.ToString(),
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.certificate.deleted", id, actor, cancellationToken);
    }

    internal async Task<GatewayCertificate> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayCertificates
               .Include(x => x.AcmeIssuer)
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("证书");

    private async Task ValidateIssuerAsync(
        CertificateValues values,
        CancellationToken cancellationToken)
    {
        if (values.Source != CertificateSources.Acme)
        {
            return;
        }

        var issuer = await db.CertificateIssuers
                         .FirstOrDefaultAsync(x => x.Id == values.AcmeIssuerId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("证书签发配置");

        if (!issuer.Enabled)
        {
            throw BusinessErrorException.Invalid("issuer_disabled", "证书签发配置已停用。");
        }
    }

    private void Apply(GatewayCertificate certificate, CertificateValues values, DateTimeOffset now)
    {
        certificate.Name = values.Name;
        certificate.Usage = values.Usage;
        certificate.Source = values.Source;
        certificate.Snis = [.. values.Snis];
        certificate.SslProtocols = [.. values.SslProtocols];
        certificate.ClientCa = values.ClientCa;
        certificate.ClientDepth = values.ClientDepth;
        certificate.AcmeDomains = [.. values.AcmeDomains];
        certificate.AcmeIssuerId = values.AcmeIssuerId;
        certificate.AutoRenew = values.AutoRenew;
        certificate.UpdatedAt = now;

        if (values.Source == CertificateSources.Acme)
        {
            return;
        }

        if (values.Pairs is { Count: > 0 })
        {
            var materials = new List<CertificateMaterial>();
            DateTimeOffset? notBefore = null;
            DateTimeOffset? notAfter = null;

            foreach (var pair in values.Pairs)
            {
                var (pairNotBefore, pairNotAfter, fingerprint, _) = CertificateRules.ValidateMaterial(pair);
                materials.Add(new CertificateMaterial(
                    PemUtil.CertificateOnly(pair.Cert),
                    protector.ProtectCertificateKey(pair.Key.Trim()),
                    fingerprint));

                notBefore = notBefore is null || pairNotBefore > notBefore ? pairNotBefore : notBefore;
                notAfter = notAfter is null || pairNotAfter < notAfter ? pairNotAfter : notAfter;
            }

            certificate.Pairs = CertificateMaterialJson.Serialize(materials);
            certificate.NotBefore = notBefore;
            certificate.ExpiresAt = notAfter;
            certificate.Status = CertificateStatuses.Issued;
            certificate.LastIssuedAt = now;
        }
    }

    private static bool MatchesStatusFilter(
        GatewayCertificate certificate,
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

    private async Task<CertificateOrder?> FindActiveOrderAsync(
        Guid certificateId,
        CancellationToken cancellationToken)
        => await db.CertificateOrders
            .AsNoTracking()
            .Where(x => x.CertificateId == certificateId
                        && (x.Status == CertificateOrderStatuses.Pending
                            || x.Status == CertificateOrderStatuses.Ready
                            || x.Status == CertificateOrderStatuses.Processing
                            || x.Status == CertificateOrderStatuses.Valid))
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<Dictionary<Guid, CertificateOrder>> LoadActiveOrdersAsync(
        IReadOnlyList<Guid> certificateIds,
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

    private CertificateResponse ToResponse(
        GatewayCertificate certificate,
        DateTimeOffset now,
        CertificateOrder? order)
    {
        var materials = CertificateMaterialJson.Parse(certificate.Pairs)
            .Select(material => new CertificateMaterialResponse(
                material.Cert,
                material.KeyFingerprint ?? string.Empty))
            .ToList();

        return new CertificateResponse(
            certificate.Id,
            certificate.DeploymentId,
            certificate.Name,
            certificate.Usage,
            certificate.Source,
            certificate.SystemManaged,
            certificate.Snis,
            certificate.SslProtocols,
            !string.IsNullOrWhiteSpace(certificate.ClientCa),
            certificate.ClientDepth,
            materials,
            certificate.AcmeIssuerId,
            certificate.AcmeDomains,
            certificate.AutoRenew,
            CertificateLifecycle.EffectiveStatus(certificate, now),
            certificate.NotBefore,
            certificate.ExpiresAt,
            certificate.LastIssuedAt,
            certificate.LastAttemptAt,
            certificate.RenewalFailures,
            CertificateLifecycle.RenewalLeadDays(certificate),
            CertificateLifecycle.RenewalDueAt(certificate),
            order?.Stage,
            order?.Status,
            certificate.LastError,
            certificate.CreatedAt,
            certificate.UpdatedAt,
            RowVersion.Read(db, certificate));
    }

    /// <summary>
    /// 同一部署内 server 证书的 SNI 必须唯一（含通配重叠）；轮换通过编辑同一证书
    /// 或 ACME 续期完成，不新建同 SNI 的第二张证书。
    /// </summary>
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

        var others = await db.GatewayCertificates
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
                    $"SNI {sni} 已被证书 {conflict.Name} 使用；请编辑该证书替换材料，或先删除旧证书。");
            }
        }
    }

    private async Task EnsureNameAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayCertificates.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_certificate", "该部署下已存在同名证书。");
        }
    }

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_certificate",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
