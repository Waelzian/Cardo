using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentOperationsService
{
    private async Task ApplyTargetAsync(
        AppDeployment deployment,
        AppDeploymentRevision? revision,
        IReadOnlyList<AppDeploymentPort> ports,
        string action,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (revision is null)
        {
            if (action == AppOperationActions.Remove)
            {
                deployment.Status = AppDeploymentStatuses.Removing;
            }

            return;
        }

        deployment.TargetRevisionId = revision.Id;
        deployment.Status = AppDeploymentStatuses.Deploying;

        await db.AppDeploymentPorts
            .Where(x => x.DeploymentId == deployment.Id)
            .ExecuteDeleteAsync(cancellationToken);
        db.AppDeploymentPorts.AddRange(ports);
        deployment.UpdatedAt = now;
    }

    private IReadOnlyList<AppDeploymentPort> BuildPorts(
        AppDeployment deployment,
        AppDeploymentRevision revision)
        => state.BuildPorts(deployment, revision);

    private async Task<AppNodePlacement> LoadNodeAsync(
        AppDeployment deployment,
        CancellationToken cancellationToken,
        bool allowMaintenance = false)
    {
        var node = await nodes.GetNodeAsync(deployment.NodeId, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("节点");

        if (!node.Online)
        {
            throw BusinessErrorException.Conflict("node_offline", "节点代理不在线，不能执行变更。");
        }

        if (node.ReadOnly)
        {
            throw BusinessErrorException.Conflict("node_read_only", "节点处于只读模式，不能执行变更。");
        }

        if (node.MaintenanceMode && !allowMaintenance)
        {
            throw BusinessErrorException.Conflict("node_maintenance", "节点处于维护状态，不能执行变更。");
        }

        return node;
    }

    private static void EnsureManifestOnNode(AppPackageManifest manifest, AppNodePlacement node)
    {
        var reasons = AppPlacementService.Evaluate(
            node,
            manifest.Spec.Constraints.Tags,
            manifest.Spec.Runtime,
            manifest.Spec.Constraints.Arch);
        if (reasons.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "node_not_eligible",
                "节点已不满足应用部署条件。",
                new Dictionary<string, object?> { ["reasons"] = reasons });
        }

        AppDeploymentService.EnsureConstraints(manifest, node);
    }

    private async Task<bool> ResolveSystemFlagAsync(
        AppPackage package,
        AppDeploymentRevision? targetRevision,
        Guid? upgradeVersionId,
        CancellationToken cancellationToken)
    {
        if (upgradeVersionId is { } upgradeId)
        {
            var verified = await verifier.LoadAsync(upgradeId, cancellationToken);
            if (verified.Package.Id != package.Id)
            {
                throw BusinessErrorException.Invalid("invalid_version", "目标版本不属于该应用包。");
            }

            return verified.Manifest.Metadata.System;
        }

        if (targetRevision is not null)
        {
            var verified = await verifier.LoadAsync(targetRevision.PackageVersionId, cancellationToken);
            return verified.Manifest.Metadata.System;
        }

        return package.System;
    }

    private async Task<AppDeployment> LoadDeploymentAsync(
        Guid id,
        CancellationToken cancellationToken)
        => await db.AppDeployments
               .FirstOrDefaultAsync(
                   x => x.Id == id && x.DeletedAt == null && x.EnvironmentId == envContext.EnvironmentId,
                   cancellationToken)
           ?? throw BusinessErrorException.NotFound("应用部署");

    private async Task<AppDeploymentOperation> LoadPendingAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var operation = await db.AppDeploymentOperations
                            .FirstOrDefaultAsync(
                                x => x.Id == id
                                     && db.AppDeployments.Any(
                                         d => d.Id == x.DeploymentId
                                              && d.DeletedAt == null
                                              && d.EnvironmentId == envContext.EnvironmentId),
                                cancellationToken)
                        ?? throw BusinessErrorException.NotFound("部署操作");

        if (operation.Status != AppOperationStatuses.PendingApproval)
        {
            throw BusinessErrorException.Conflict("not_pending_approval", "操作不在待审批状态。");
        }

        if (operation.ExpiresAt is { } expires && expires < clock.UtcNow)
        {
            throw BusinessErrorException.Conflict("approval_expired", "审批已过期，请重新发起。");
        }

        return operation;
    }

    private static Task EnsureDifferentUserAsync(
        AppDeploymentOperation operation,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var sameId = operation.RequestedByUserId is not null
                     && actor.Id is not null
                     && operation.RequestedByUserId == actor.Id;
        var sameName = !string.IsNullOrWhiteSpace(actor.Name)
                       && string.Equals(
                           operation.RequestedByName,
                           actor.Name,
                           StringComparison.OrdinalIgnoreCase);

        if (sameId || sameName)
        {
            throw BusinessErrorException.Forbidden(
                "self_approval_forbidden",
                "申请人不能审批自己的操作。");
        }

        return Task.CompletedTask;
    }

    private static void EnsureCanApply(AppDeployment deployment)
    {
        if (deployment.AppliedRevisionId is null)
        {
            throw BusinessErrorException.Conflict(
                "deployment_not_applied",
                "部署尚未成功应用，不能升级、回滚或修改配置。");
        }

        if (deployment.Status is AppDeploymentStatuses.Removing or AppDeploymentStatuses.Removed)
        {
            throw BusinessErrorException.Conflict("deployment_removing", "部署正在移除。");
        }
    }

    private async Task<bool> HasActiveOperationAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.AppDeploymentOperations
            .AsNoTracking()
            .AnyAsync(
                x => x.DeploymentId == deploymentId
                     && (x.Status == AppOperationStatuses.PendingApproval
                         || x.Status == AppOperationStatuses.Queued
                         || x.Status == AppOperationStatuses.Running),
                cancellationToken);

    private async Task TryDispatchAsync(Guid nodeId, CancellationToken cancellationToken)
    {
        await dispatcher.DispatchQueuedAsync(nodeId, cancellationToken);
    }

    /// <summary>通知部署状态观察者；失败只记录，不影响审批结果。</summary>
    private async Task NotifyLifecycleObserversAsync(
        Guid appDeploymentId,
        CancellationToken cancellationToken)
    {
        foreach (var observer in lifecycleObservers)
        {
            try
            {
                await observer.OnDeploymentChangedAsync(appDeploymentId, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "应用部署 {DeploymentId} 生命周期观察者 {Observer} 执行失败。",
                    appDeploymentId,
                    observer.GetType().Name);
            }
        }
    }
}
