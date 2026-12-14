using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Background;
using Cardo.Certificates.Contracts;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Models;
using Cardo.Certificates.Security;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Certificates.Services;

/// <summary>
/// 平台证书中心的写模型：证书库存、材料版本、ACME 参数与续期入口。
/// 证书不携带部署/SNI/TLS 协议；绑定与推送由目标模块处理。
/// </summary>
public sealed class CertificateInventoryService(
    CardoDbContext db,
    CertificateSecretProtector protector,
    CertificateIssuerService issuers,
    IEnumerable<ICertificateTarget> targets,
    AcmeIssuanceQueue issuanceQueue,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<CertificateResponse> CreateAsync(
        CertificateUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var values = CertificateRules.Validate(request, isCreate: true);
        await EnsureNameAvailableAsync(null, values.Name, cancellationToken);
        await ValidateIssuerAsync(values, cancellationToken);

        var now = clock.UtcNow;
        var certificate = new Certificate
        {
            Id = Guid.CreateVersion7(),
            Name = values.Name,
            Source = values.Source,
            Status = values.Source == CertificateSources.Acme
                ? CertificateStatuses.Pending
                : CertificateStatuses.Issued,
            MaterialVersion = values.Source == CertificateSources.Acme ? 0 : 1,
            AcmeIssuerId = values.AcmeIssuerId,
            AcmeDomains = [.. values.AcmeDomains],
            AutoRenew = values.Source == CertificateSources.Acme && values.AutoRenew,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        ApplyMaterial(certificate, values, now);
        db.Certificates.Add(certificate);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_certificate", "已存在同名证书。");
        }

        await WriteAuditAsync("certificate.created", certificate.Id, actor, cancellationToken);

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
        CertificateRowVersion.Apply(db, certificate, request.Version);

        if (request.Certificate.Source is { } source
            && source != certificate.Source)
        {
            throw BusinessErrorException.Invalid("source_immutable", "证书来源创建后不可更改。");
        }

        var values = CertificateRules.Validate(
            request.Certificate with { Source = certificate.Source },
            isCreate: false);

        await EnsureNameAvailableAsync(id, values.Name, cancellationToken);
        await ValidateIssuerAsync(values, cancellationToken);

        var materialChanged = false;

        if (certificate.Source == CertificateSources.Acme)
        {
            await ApplyAcmeUpdateAsync(certificate, values, cancellationToken);
        }
        else
        {
            certificate.Name = values.Name;
            certificate.AutoRenew = false;
            certificate.UpdatedAt = clock.UtcNow;

            if (values.Pairs is { Count: > 0 })
            {
                ApplyMaterial(certificate, values, clock.UtcNow);
                certificate.MaterialVersion++;
                materialChanged = true;
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw CertificateRowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_certificate", "已存在同名证书。");
        }

        await WriteAuditAsync("certificate.updated", certificate.Id, actor, cancellationToken);

        if (materialChanged)
        {
            await NotifyMaterialChangedAsync(certificate, cancellationToken);
        }

        return await GetAsync(certificate.Id, cancellationToken);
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
        await WriteAuditAsync("certificate.renew_requested", id, actor, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);
        var bindings = await LoadBindingsAsync(id, cancellationToken);

        if (bindings.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "certificate_in_use",
                "证书仍绑定到网关；请先在证书中心解除绑定。",
                new Dictionary<string, object?>
                {
                    ["bindings"] = bindings.Select(x => new
                    {
                        binding_id = x.BindingId,
                        target_id = x.TargetId,
                        target_name = x.TargetName,
                        usage = x.Usage,
                    }).ToList(),
                });
        }

        db.Certificates.Remove(certificate);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("certificate.deleted", id, actor, cancellationToken);
    }

    internal async Task<Certificate> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.Certificates
               .Include(x => x.AcmeIssuer)
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("证书");

    internal async Task<CertificateResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);
        var order = await FindActiveOrderAsync(id, cancellationToken);
        var bindings = await LoadBindingsAsync(id, cancellationToken);
        return CertificateResponseMapper.ToResponse(db, certificate, order, clock.UtcNow, bindings);
    }

    private async Task ApplyAcmeUpdateAsync(
        Certificate certificate,
        CertificateValues values,
        CancellationToken cancellationToken)
    {
        var issuer = await db.CertificateIssuers
                         .FirstOrDefaultAsync(x => x.Id == values.AcmeIssuerId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("证书签发配置");

        if (!issuer.Enabled)
        {
            throw BusinessErrorException.Invalid("issuer_disabled", "证书签发配置已停用。");
        }

        if (certificate.AcmeIssuerId != issuer.Id)
        {
            var hasActiveOrder = await db.CertificateOrders.AnyAsync(
                x => x.CertificateId == certificate.Id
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

            await ValidateIssuerAsync(values, cancellationToken);
            await issuers.EnsureDomainsResolvableAsync(issuer, values.AcmeDomains, cancellationToken);
        }

        certificate.Name = values.Name;
        certificate.AcmeIssuerId = issuer.Id;
        certificate.AcmeDomains = [.. values.AcmeDomains];
        certificate.AutoRenew = values.AutoRenew;
        certificate.UpdatedAt = clock.UtcNow;
    }

    private void ApplyMaterial(Certificate certificate, CertificateValues values, DateTimeOffset now)
    {
        if (values.Pairs is not { Count: > 0 })
        {
            return;
        }

        var materials = new List<CertificateMaterial>();
        DateTimeOffset? notBefore = null;
        DateTimeOffset? notAfter = null;

        foreach (var pair in values.Pairs)
        {
            materials.Add(new CertificateMaterial(
                PemUtil.CertificateOnly(pair.Cert),
                protector.ProtectCertificateKey(pair.Key.Trim()),
                pair.KeyFingerprint));

            notBefore = notBefore is null || pair.NotBefore > notBefore ? pair.NotBefore : notBefore;
            notAfter = notAfter is null || pair.NotAfter < notAfter ? pair.NotAfter : notAfter;
        }

        certificate.Pairs = CertificateMaterialJson.Serialize(materials);
        certificate.NotBefore = notBefore;
        certificate.ExpiresAt = notAfter;
        certificate.Status = CertificateStatuses.Issued;
        certificate.LastIssuedAt = now;
    }

    private async Task NotifyMaterialChangedAsync(
        Certificate certificate,
        CancellationToken cancellationToken)
    {
        foreach (var target in targets)
        {
            await target.OnMaterialChangedAsync(
                certificate.Id,
                certificate.MaterialVersion,
                cancellationToken);
        }
    }

    private async Task<IReadOnlyList<CertificateTargetBindingInfo>> LoadBindingsAsync(
        Guid certificateId,
        CancellationToken cancellationToken)
    {
        var result = new List<CertificateTargetBindingInfo>();

        foreach (var target in targets)
        {
            var map = await target.ListBindingsAsync([certificateId], cancellationToken);
            if (map.TryGetValue(certificateId, out var bindings))
            {
                result.AddRange(bindings);
            }
        }

        return result;
    }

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

    private async Task EnsureNameAvailableAsync(
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.Certificates.AnyAsync(
            x => x.Name == name && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_certificate", "已存在同名证书。");
        }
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

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "certificate",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
