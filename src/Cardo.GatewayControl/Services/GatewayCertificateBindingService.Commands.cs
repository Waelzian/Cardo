using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayCertificateBindingService
{
    public async Task<CertificateBindingResponse> CreateAsync(
        Guid deploymentId,
        CertificateBindingUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await GatewayLocking.LockConfigurationAndDeploymentAsync(db, deploymentId, cancellationToken);

        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var grant = await grants.RequireGrantAsync(
            deploymentId, envContext.EnvironmentId, envContext.IsPlatformAdmin, cancellationToken);
        if (!await db.Certificates.AnyAsync(
                x => x.Id == request.CertificateId && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken))
        {
            throw BusinessErrorException.NotFound("证书");
        }

        var certificate = await certificates.FindAsync(request.CertificateId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("证书");
        var effective = request with { ClientCa = request.ClearClientCa ? null : request.ClientCa };
        var values = CertificateBindingRules.Validate(effective);
        var name = string.IsNullOrWhiteSpace(request.Name)
            ? certificate.Name
            : GatewayValidation.RequiredText(request.Name, 100, "绑定名称");

        EnsureCertificateUsable(certificate, deployment);
        GatewayGrantPolicy.EnsureCertificateBindingAllowed(grant, values.Usage, values.Snis);
        await EnsureNameAvailableAsync(deploymentId, null, name, cancellationToken);

        if (values.Usage == CertificateUsages.Server)
        {
            await EnsureSnisAvailableAsync(deploymentId, null, values.Snis, cancellationToken);
        }

        var now = clock.UtcNow;
        var binding = new GatewayCertificateBinding
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = envContext.EnvironmentId,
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
            await transaction.CommitAsync(cancellationToken);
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
        var deploymentId = await db.GatewayCertificateBindings
            .AsNoTracking()
            .Where(x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId)
            .Select(x => (Guid?)x.DeploymentId)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw BusinessErrorException.NotFound("证书绑定");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await GatewayLocking.LockConfigurationAndDeploymentAsync(db, deploymentId, cancellationToken);

        var binding = await FindAsync(id, cancellationToken);
        var deployment = await deployments.FindAsync(binding.DeploymentId, cancellationToken);
        var grant = await grants.RequireGrantAsync(
            binding.DeploymentId, envContext.EnvironmentId, envContext.IsPlatformAdmin, cancellationToken);

        if (binding.Status == CertificateBindingStatuses.Syncing)
        {
            throw BusinessErrorException.Conflict(
                "binding_sync_in_progress",
                "该证书绑定正在系统发布，请等待收敛后再修改。");
        }

        var certificateId = request.Binding.CertificateId == Guid.Empty
            ? binding.CertificateId
            : request.Binding.CertificateId;
        var certificateChanged = certificateId != binding.CertificateId;
        if (certificateChanged
            && !await db.Certificates.AnyAsync(
                x => x.Id == certificateId && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken))
        {
            throw BusinessErrorException.NotFound("证书");
        }

        var certificate = await certificates.FindAsync(certificateId, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("证书");

        EnsureCertificateUsable(certificate, deployment);

        var effective = request.Binding with
        {
            ClientDepth = request.Binding.ClientDepth ?? binding.ClientDepth,
            ClientCa = request.Binding.ClearClientCa ? null : request.Binding.ClientCa,
        };
        var values = CertificateBindingRules.Validate(effective);
        var clientCa = request.Binding.ClearClientCa
            ? null
            : !string.IsNullOrWhiteSpace(request.Binding.ClientCa)
                ? values.ClientCa
                : binding.ClientCa;
        var name = string.IsNullOrWhiteSpace(request.Binding.Name)
            ? binding.Name
            : GatewayValidation.RequiredText(request.Binding.Name, 100, "绑定名称");

        Cardo.Certificates.Infrastructure.CertificateRowVersion.Apply(db, binding, request.Version);
        GatewayGrantPolicy.EnsureCertificateBindingAllowed(grant, values.Usage, values.Snis);
        await EnsureNameAvailableAsync(binding.DeploymentId, id, name, cancellationToken);
        await usage.EnsureUpdateAllowedAsync(binding, values.Snis, values.Usage, cancellationToken);

        if (values.Usage == CertificateUsages.Server)
        {
            await EnsureSnisAvailableAsync(binding.DeploymentId, id, values.Snis, cancellationToken);
        }

        if (certificateChanged
            && await db.GatewayCertificateBindings.AnyAsync(
                x => x.DeploymentId == binding.DeploymentId
                     && x.CertificateId == certificate.Id
                     && x.Usage == values.Usage
                     && x.Id != id,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "duplicate_certificate_binding",
                "该部署下同一证书与用途只能绑定一次。");
        }

        binding.CertificateId = certificate.Id;
        if (certificateChanged)
        {
            binding.MaterialVersion = certificate.MaterialVersion;
            binding.AppliedMaterialVersion = 0;
        }

        binding.Name = name;
        binding.Usage = values.Usage;
        binding.Snis = [.. values.Snis];
        binding.SslProtocols = [.. values.SslProtocols];
        binding.ClientCa = clientCa;
        binding.ClientDepth = values.ClientDepth;
        binding.Status = CertificateBindingStatuses.Pending;
        binding.LastError = null;
        binding.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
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

        if (certificate.Source == CertificateSources.Acme
            && certificate.Status is CertificateStatuses.Issued or CertificateStatuses.Expiring)
        {
            await TryPushAsync(binding, cancellationToken);
        }

        return await GetAsync(binding.Id, cancellationToken);
    }

    private static void EnsureCertificateUsable(
        CertificateDescriptor certificate,
        GatewayDeployment deployment)
    {
        if (certificate.Source == CertificateSources.Manual && certificate.MaterialVersion <= 0)
        {
            throw BusinessErrorException.Conflict(
                "certificate_without_material",
                "该证书没有可用材料，不能绑定。");
        }

        if (certificate.Source == CertificateSources.Acme && !deployment.CertificatePushEnabled)
        {
            throw BusinessErrorException.Conflict(
                "certificate_push_disabled",
                "该网关未开启证书推送，不能绑定或修改 ACME 证书。");
        }
    }
}
