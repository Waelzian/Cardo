using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Background;
using Cardo.Certificates.Contracts;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Models;
using Cardo.Certificates.Security;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Certificates.Services;

/// <summary>
/// 平台证书中心的写模型：证书库存、材料版本、ACME 参数与续期入口。
/// 证书不携带部署/SNI/TLS 协议；绑定与推送由目标模块处理。
/// </summary>
public sealed partial class CertificateInventoryService
{
    private readonly CardoDbContext db;
    private readonly CertificateSecretProtector protector;
    private readonly CertificateIssuerService issuers;
    private readonly IEnumerable<ICertificateTarget> targets;
    private readonly AcmeIssuanceQueue issuanceQueue;
    private readonly IEnvironmentContext envContext;
    private readonly AuditEventWriter audit;
    private readonly IClock clock;

    public CertificateInventoryService(
        CardoDbContext db,
        CertificateSecretProtector protector,
        CertificateIssuerService issuers,
        IEnumerable<ICertificateTarget> targets,
        AcmeIssuanceQueue issuanceQueue,
        IEnvironmentContext envContext,
        AuditEventWriter audit,
        IClock clock)
    {
        this.db = db;
        this.protector = protector;
        this.issuers = issuers;
        this.targets = targets;
        this.issuanceQueue = issuanceQueue;
        this.envContext = envContext;
        this.audit = audit;
        this.clock = clock;
    }

    public async Task<CertificateResponse> CreateAsync(
        CertificateUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var values = CertificateRules.Validate(request, isCreate: true);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockConfigurationAsync(cancellationToken);
        await EnsureNameAvailableAsync(null, values.Name, cancellationToken);
        await ValidateIssuerAsync(values, cancellationToken);

        var now = clock.UtcNow;
        var certificate = new Certificate
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = envContext.EnvironmentId,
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

        await transaction.CommitAsync(cancellationToken);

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
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockConfigurationAsync(cancellationToken);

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

        await transaction.CommitAsync(cancellationToken);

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
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockConfigurationAsync(cancellationToken);

        var certificate = await FindAsync(id, cancellationToken);

        if (CertificateLifecycle.IsIssuanceInProgress(certificate.Status)
            || await db.CertificateOrders.AnyAsync(
                x => x.CertificateId == id
                     && (x.Status == CertificateOrderStatuses.Pending
                         || x.Status == CertificateOrderStatuses.Ready
                         || x.Status == CertificateOrderStatuses.Processing
                         || x.Status == CertificateOrderStatuses.Valid),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "issuance_in_progress",
                "证书正在签发，完成后才能删除。");
        }

        var bindings = await LoadBindingsAsync(id, cancellationToken);

        if (bindings.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "certificate_in_use",
                "证书仍被网关实例使用；请先在证书绑定页解除绑定。",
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
        await transaction.CommitAsync(cancellationToken);
        await WriteAuditAsync("certificate.deleted", id, actor, cancellationToken);
    }

    private Task LockConfigurationAsync(CancellationToken cancellationToken)
        => db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.Configuration],
            cancellationToken);

    internal async Task<Certificate> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.Certificates
               .Include(x => x.AcmeIssuer)
               .FirstOrDefaultAsync(x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId, cancellationToken)
           ?? throw BusinessErrorException.NotFound("证书");

    internal async Task<CertificateResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var certificate = await FindAsync(id, cancellationToken);
        var order = await FindActiveOrderAsync(id, cancellationToken);
        var bindings = await LoadBindingsAsync(id, cancellationToken);
        return CertificateResponseMapper.ToResponse(db, certificate, order, clock.UtcNow, bindings);
    }
}
