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

public sealed partial class CertificateInventoryService
{
    private async Task ApplyAcmeUpdateAsync(
        Certificate certificate,
        CertificateValues values,
        CancellationToken cancellationToken)
    {
        var issuer = await db.CertificateIssuers
                         .FirstOrDefaultAsync(x => x.Id == values.AcmeIssuerId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("证书签发配置");

        var issuerChanged = certificate.AcmeIssuerId != issuer.Id;
        var domainsChanged = !certificate.AcmeDomains
            .SequenceEqual(values.AcmeDomains, StringComparer.OrdinalIgnoreCase);

        if (issuerChanged || domainsChanged)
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
                    "该证书有进行中的 ACME 订单，暂不能修改签发配置或域名。");
            }

            if (!issuer.Enabled)
            {
                throw BusinessErrorException.Invalid(
                    "issuer_disabled",
                    "证书签发配置已停用，只能修改证书名称或自动续期开关。");
            }

            await EnsureDomainsResolvableAsync(issuer, values.AcmeDomains, cancellationToken);
        }

        certificate.Name = values.Name;
        certificate.AcmeIssuerId = issuer.Id;
        certificate.AcmeDomains = [.. values.AcmeDomains];
        certificate.AutoRenew = values.AutoRenew;
        certificate.UpdatedAt = clock.UtcNow;
    }

    private Task EnsureDomainsResolvableAsync(
        CertificateIssuer issuer,
        IReadOnlyList<string> domains,
        CancellationToken cancellationToken)
        => issuers.EnsureDomainsResolvableAsync(issuer, domains, cancellationToken);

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

        if (issuer.Provider == CertificateIssuerProviders.Http01)
        {
            CertificateIssuerService.EnsureNoHttp01Wildcard(values.AcmeDomains);
        }
    }

    private async Task EnsureNameAvailableAsync(
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.Certificates.AnyAsync(
            x => x.EnvironmentId == envContext.EnvironmentId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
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
