using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayCertificateBindingService
{
    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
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

        if (binding.Status == CertificateBindingStatuses.Syncing)
        {
            throw BusinessErrorException.Conflict(
                "binding_sync_in_progress",
                "该证书绑定正在系统发布，请等待收敛后再删除。");
        }

        await deployments.FindAsync(binding.DeploymentId, cancellationToken);
        var certificate = await certificates.FindAsync(binding.CertificateId, cancellationToken);

        await usage.EnsureDeleteAllowedAsync(binding, cancellationToken);

        var needsSystemRemoval = certificate?.Source == CertificateSources.Acme
                                 && binding.AppliedMaterialVersion > 0;
        GatewayRelease? removalRelease = null;

        if (needsSystemRemoval)
        {
            removalRelease = await push.StageRemovalReleaseAsync(binding, cancellationToken);
        }

        db.GatewayCertificateBindings.Remove(binding);
        await ResourcePatchCleanup.RemoveAsync(
            db,
            binding.DeploymentId,
            SnapshotResourceKinds.Ssl,
            binding.Id.ToString(),
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await WriteAuditAsync("gateway.certificate_binding.deleted", id, actor, cancellationToken);

        if (removalRelease is not null)
        {
            await push.WriteReleaseAuditAsync(binding, removalRelease, remove: true, cancellationToken);
        }
    }
}
