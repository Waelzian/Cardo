using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 证书绑定的系统发布：以当前已生效快照为基线，加入/移除一张 ssl 资源，
/// 生成 source=acme、scope=certificates 的发布。证书材料由平台证书中心提供，
/// 本服务只负责网关数据面语义。
/// </summary>
public sealed partial class GatewayCertificatePushService(
    CardoDbContext db,
    ICertificateQuery certificates,
    GatewaySecretProtector protector,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<Guid> PushAsync(Guid bindingId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var deploymentId = await db.GatewayCertificateBindings
            .AsNoTracking()
            .Where(x => x.Id == bindingId)
            .Select(x => (Guid?)x.DeploymentId)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw BusinessErrorException.NotFound("证书绑定");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await GatewayLocking.LockConfigurationAndDeploymentAsync(db, deploymentId, cancellationToken);

        var binding = await db.GatewayCertificateBindings
            .FirstOrDefaultAsync(x => x.Id == bindingId && x.DeploymentId == deploymentId, cancellationToken)
            ?? throw BusinessErrorException.NotFound("证书绑定");
        var deployment = await db.GatewayDeployments
            .FirstOrDefaultAsync(
                x => x.Id == deploymentId && x.DeletedAt == null,
                cancellationToken)
            ?? throw BusinessErrorException.Conflict(
                "deployment_offline",
                "网关实例已下线，不能创建证书系统发布。");

        GatewayCapabilityPolicy.Ensure(deployment, GatewayOperation.CertificatePush);
        EnsureReadyForSystemRelease(binding, deployment);

        var baseSnapshot = await LoadBaseSnapshotAsync(deploymentId, cancellationToken);
        var resources = baseSnapshot?.Resources
            .Where(x => !(x.Kind == SnapshotResourceKinds.Ssl && x.ResourceId == binding.Id.ToString()))
            .ToList() ?? [];

        var materials = await certificates.GetMaterialsAsync([binding.CertificateId], cancellationToken);

        if (!materials.TryGetValue(binding.CertificateId, out var pairs) || pairs.Count == 0)
        {
            throw BusinessErrorException.Conflict(
                "certificate_without_material",
                "证书尚未签发或材料不可用。");
        }

        var (sslBody, secrets) = CertificateBindingSslCompiler.Build(binding, pairs);

        var release = await StageReleaseAsync(
            binding,
            deployment,
            baseSnapshot,
            resources,
            sslBody,
            secrets,
            remove: false,
            now,
            cancellationToken);

        binding.Status = CertificateBindingStatuses.Syncing;
        binding.SyncReleaseId = release.Id;
        binding.LastError = null;
        binding.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await WriteReleaseAuditAsync(binding, release, remove: false, cancellationToken);
        return release.Id;
    }

    /// <summary>
    /// 在调用方的删除事务与锁内固化移除发布；若部署尚未收敛或存在进行中的发布则阻止删除。
    /// 调用方随后删除绑定行并保存，发布与绑定删除在同一事务提交。
    /// </summary>
    internal async Task<GatewayRelease?> StageRemovalReleaseAsync(
        GatewayCertificateBinding binding,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var deployment = await db.GatewayDeployments
            .FirstOrDefaultAsync(
                x => x.Id == binding.DeploymentId && x.DeletedAt == null,
                cancellationToken);

        if (deployment is null)
        {
            return null;
        }

        if (deployment.TargetReleaseId != deployment.AppliedReleaseId)
        {
            throw BusinessErrorException.Conflict(
                "deployment_not_converged",
                "该部署存在未收敛发布；请等待收敛后再删除证书绑定。");
        }

        EnsureNoActiveRelease(binding.DeploymentId);

        var baseSnapshot = await LoadBaseSnapshotAsync(binding.DeploymentId, cancellationToken);
        var resources = baseSnapshot?.Resources
            .Where(x => !(x.Kind == SnapshotResourceKinds.Ssl && x.ResourceId == binding.Id.ToString()))
            .ToList() ?? [];

        return await StageReleaseAsync(
            binding,
            deployment,
            baseSnapshot,
            resources,
            null,
            [],
            remove: true,
            now,
            cancellationToken);
    }

    /// <summary>系统移除发布失败后的补偿重试：基于当前已生效快照再次移除目标 ssl 资源。</summary>
    public async Task<Guid?> RetryRemovalAsync(
        Guid deploymentId,
        Guid sslResourceId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await GatewayLocking.LockConfigurationAndDeploymentAsync(db, deploymentId, cancellationToken);

        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken);

        if (deployment is null
            || deployment.TargetReleaseId != deployment.AppliedReleaseId
            || await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            return null;
        }

        var baseSnapshot = await LoadBaseSnapshotAsync(deploymentId, cancellationToken);
        var targetId = sslResourceId.ToString();

        if (baseSnapshot is null
            || !baseSnapshot.Resources.Any(x => x.Kind == SnapshotResourceKinds.Ssl && x.ResourceId == targetId))
        {
            return null;
        }

        var resources = baseSnapshot.Resources
            .Where(x => !(x.Kind == SnapshotResourceKinds.Ssl && x.ResourceId == targetId))
            .ToList();
        var placeholder = new GatewayCertificateBinding
        {
            Id = sslResourceId,
            DeploymentId = deploymentId,
            Name = sslResourceId.ToString(),
            CertificateId = Guid.Empty,
        };

        var release = await StageReleaseAsync(
            placeholder,
            deployment,
            baseSnapshot,
            resources,
            null,
            [],
            remove: true,
            now,
            cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.certificate_binding.removal_retried",
            null,
            "system",
            "gateway_certificate_binding",
            sslResourceId.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = deploymentId,
                release_id = release.Id,
            }),
            null,
            cancellationToken);

        return release.Id;
    }

    private void EnsureReadyForSystemRelease(
        GatewayCertificateBinding binding,
        GatewayDeployment deployment)
    {
        if (binding.SyncReleaseId is not null)
        {
            throw BusinessErrorException.Conflict(
                "binding_sync_in_progress",
                "该证书绑定已有进行中的系统发布。");
        }

        if (deployment.TargetReleaseId != deployment.AppliedReleaseId)
        {
            throw BusinessErrorException.Conflict(
                "deployment_not_converged",
                "该部署存在未收敛发布；证书系统发布将在收敛后重试。");
        }

        if (db.GatewayReleases.Any(
                x => x.DeploymentId == binding.DeploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying)))
        {
            throw BusinessErrorException.Conflict(
                "release_in_progress",
                "该部署有进行中的发布，证书系统发布将排队到下一轮。");
        }
    }

    private void EnsureNoActiveRelease(Guid deploymentId)
    {
        if (db.GatewayReleases.Any(
                x => x.DeploymentId == deploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying)))
        {
            throw BusinessErrorException.Conflict(
                "release_in_progress",
                "该部署有进行中的发布，请收敛后再删除证书绑定。");
        }
    }

    internal Task WriteReleaseAuditAsync(
        GatewayCertificateBinding binding,
        GatewayRelease release,
        bool remove,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            "gateway.certificate_binding.system_release",
            null,
            "system",
            "gateway_certificate_binding",
            binding.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = binding.DeploymentId,
                certificate_id = binding.CertificateId,
                version = release.Version,
                release_id = release.Id,
                action = remove ? "removed" : "issued",
            }),
            null,
            cancellationToken);
}
