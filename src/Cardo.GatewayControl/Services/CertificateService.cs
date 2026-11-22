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
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<CertificateResponse>> ListAsync(
        Guid deploymentId,
        string? usage,
        string? source,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var data = db.GatewayCertificates.Where(x => x.DeploymentId == deploymentId);

        if (!string.IsNullOrWhiteSpace(usage))
        {
            data = data.Where(x => x.Usage == usage);
        }

        if (!string.IsNullOrWhiteSpace(source))
        {
            data = data.Where(x => x.Source == source);
        }

        if (query.NormalizedSearch is { } search)
        {
            data = data.Where(x => EF.Functions.ILike(x.Name, $"%{search}%"));
        }

        var total = await data.CountAsync(cancellationToken);
        var certificates = await data
            .OrderBy(x => x.Name)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<CertificateResponse>(
            certificates.Select(x => ToResponse(db, x)).ToList(),
            total);
    }

    public async Task<CertificateResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);
        return ToResponse(db, certificate);
    }

    public async Task<CertificateResponse> CreateAsync(
        Guid deploymentId,
        CertificateUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        var values = CertificateRules.Validate(request, isCreate: true);
        await EnsureNameAvailableAsync(deploymentId, null, values.Name, cancellationToken);
        await ValidateIssuerAsync(values, cancellationToken);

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

        return ToResponse(db, certificate);
    }

    public async Task<CertificateResponse> UpdateAsync(
        Guid id,
        UpdateCertificateRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);
        RowVersion.Apply(db, certificate, request.Version);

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
        return ToResponse(db, certificate);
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

        issuanceQueue.Enqueue(id, renewal: true);
        await WriteAuditAsync("gateway.certificate.renew_requested", id, actor, cancellationToken);
        return ToResponse(db, certificate);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);

        var references = await db.GatewayUpstreamClusters
            .Where(x => x.TlsClientCertId == id)
            .Select(x => x.Name)
            .Take(10)
            .ToListAsync(cancellationToken);

        if (references.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "certificate_in_use",
                $"证书仍被上游集群引用：{string.Join('、', references)}。");
        }

        db.GatewayCertificates.Remove(certificate);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.certificate.deleted", id, actor, cancellationToken);
    }

    internal async Task<GatewayCertificate> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayCertificates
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

                notBefore = notBefore is null || pairNotBefore < notBefore ? pairNotBefore : notBefore;
                notAfter = notAfter is null || pairNotAfter > notAfter ? pairNotAfter : notAfter;
            }

            certificate.Pairs = CertificateMaterialJson.Serialize(materials);
            certificate.NotBefore = notBefore;
            certificate.ExpiresAt = notAfter;
            certificate.Status = StatusFor(notAfter, now);
            certificate.LastIssuedAt = now;
        }
    }

    private static string StatusFor(DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        if (expiresAt is null)
        {
            return CertificateStatuses.Issued;
        }

        if (expiresAt <= now)
        {
            return CertificateStatuses.Expired;
        }

        return expiresAt <= now.AddDays(30)
            ? CertificateStatuses.Expiring
            : CertificateStatuses.Issued;
    }

    private static CertificateResponse ToResponse(CardoDbContext db, GatewayCertificate certificate)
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
            certificate.Status,
            certificate.NotBefore,
            certificate.ExpiresAt,
            certificate.LastIssuedAt,
            certificate.LastError,
            certificate.CreatedAt,
            certificate.UpdatedAt,
            RowVersion.Read(db, certificate));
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
