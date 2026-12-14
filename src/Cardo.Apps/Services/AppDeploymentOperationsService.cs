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

/// <summary>
/// 生命周期操作与双人审批。系统应用动作先 pending_approval；批准后才切换目标修订并排队。
/// 所有写操作带审计，详情不记录密钥。
/// </summary>
public sealed class AppDeploymentOperationsService(
    CardoDbContext db,
    AppDeploymentPlanner planner,
    AppDeploymentDispatcher dispatcher,
    INodeDirectory nodes,
    AuditEventWriter audit,
    IClock clock,
    IOptions<AppStoreOptions> options,
    IEnumerable<IAppDeploymentLifecycleObserver> lifecycleObservers,
    ILogger<AppDeploymentOperationsService> logger)
{
    public async Task<AppDeploymentOperationSummary> RequestAsync(
        Guid deploymentId,
        AppDeploymentOperationRequest request,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await LoadDeploymentAsync(deploymentId, cancellationToken);
        var package = await db.AppPackages
            .AsNoTracking()
            .FirstAsync(x => x.Id == deployment.PackageId, cancellationToken);

        var action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
        if (!AppOperationActions.IsValid(action) || action == AppOperationActions.Install)
        {
            throw BusinessErrorException.Invalid("invalid_action", "不支持的生命周期动作。");
        }

        if (await HasActiveOperationAsync(deploymentId, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "operation_in_progress",
                "该部署已有进行中的操作，请等待结束。");
        }

        var targetRevision = deployment.TargetRevisionId is null
            ? null
            : await db.AppDeploymentRevisions
                .AsNoTracking()
                .FirstAsync(x => x.Id == deployment.TargetRevisionId, cancellationToken);

        AppDeploymentRevision? newRevision = null;
        IReadOnlyList<AppDeploymentPort> newPorts = [];
        var nextNumber = targetRevision?.Number + 1 ?? 1;

        switch (action)
        {
            case AppOperationActions.Upgrade:
                EnsureCanApply(deployment);
                (newRevision, newPorts) = await BuildUpgradeAsync(
                    deployment,
                    targetRevision,
                    request,
                    nextNumber,
                    actor,
                    cancellationToken);
                break;

            case AppOperationActions.Reconfigure:
                EnsureCanApply(deployment);
                (newRevision, newPorts) = await BuildReconfigureAsync(
                    deployment,
                    targetRevision,
                    request,
                    nextNumber,
                    actor,
                    cancellationToken);
                break;

            case AppOperationActions.Rollback:
                EnsureCanApply(deployment);
                (newRevision, newPorts) = await BuildRollbackAsync(
                    deployment,
                    request,
                    nextNumber,
                    actor,
                    cancellationToken);
                break;

            case AppOperationActions.Start:
                if (deployment.Status != AppDeploymentStatuses.Stopped)
                {
                    throw BusinessErrorException.Conflict("deployment_not_stopped", "只有已停止的部署可以启动。");
                }

                break;

            case AppOperationActions.Stop:
                if (deployment.AppliedRevisionId is null
                    || deployment.Status is AppDeploymentStatuses.Stopped or AppDeploymentStatuses.Removed)
                {
                    throw BusinessErrorException.Conflict("deployment_not_running", "部署没有可停止的运行实例。");
                }

                break;

            case AppOperationActions.Restart:
                // 重启只对有运行实例的部署有意义；停止中的部署应先 start。
                if (deployment.AppliedRevisionId is null
                    || deployment.Status is AppDeploymentStatuses.Stopped or AppDeploymentStatuses.Removed)
                {
                    throw BusinessErrorException.Conflict("deployment_not_running", "部署没有可重启的运行实例。");
                }

                break;

            case AppOperationActions.Remove:
                await planner.EnsureNotRequiredAsync(deployment, package.Slug, cancellationToken);
                break;
        }

        var now = clock.UtcNow;
        var isSystem = package.System;
        var status = isSystem ? AppOperationStatuses.PendingApproval : AppOperationStatuses.Queued;

        var operation = new AppDeploymentOperation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            RevisionId = newRevision?.Id,
            Action = action,
            Status = status,
            RequestedByUserId = actor.Id,
            RequestedByName = actor.Name,
            ExpiresAt = isSystem ? now.AddHours(options.Value.ApprovalExpiryHours) : null,
            CreatedAt = now,
        };

        if (newRevision is not null)
        {
            db.AppDeploymentRevisions.Add(newRevision);
        }

        db.AppDeploymentOperations.Add(operation);

        if (!isSystem)
        {
            await ApplyTargetAsync(deployment, newRevision, newPorts, action, now, cancellationToken);
        }

        deployment.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "app.deployment.operation_requested",
            actor.Id,
            actor.Name,
            "app_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                action,
                operation = operation.Id,
                status,
                revision = newRevision?.Number,
            }),
            actor.IpAddress,
            cancellationToken);

        if (status == AppOperationStatuses.Queued)
        {
            await TryDispatchAsync(deployment.NodeId, cancellationToken);
        }

        return AppDeploymentMapper.ToOperation(operation, []);
    }

    public async Task<AppDeploymentOperationSummary> ApproveAsync(
        Guid operationId,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var operation = await LoadPendingAsync(operationId, cancellationToken);
        EnsureDifferentUser(operation, actor);

        var deployment = await LoadDeploymentAsync(operation.DeploymentId, cancellationToken);
        var revision = operation.RevisionId is null
            ? null
            : await db.AppDeploymentRevisions
                .AsNoTracking()
                .FirstAsync(x => x.Id == operation.RevisionId, cancellationToken);
        var ports = revision is null ? [] : BuildPorts(deployment, revision);

        if (revision is not null)
        {
            await planner.EnsurePortsAvailableAsync(
                deployment.NodeId,
                ports,
                deployment.Id,
                cancellationToken);
        }

        var now = clock.UtcNow;
        operation.Status = AppOperationStatuses.Queued;
        operation.ApprovedByUserId = actor.Id;
        operation.ApprovedByName = actor.Name;
        operation.ApprovedAt = now;
        operation.ExpiresAt = null;

        if (revision is not null)
        {
            await ApplyTargetAsync(
                deployment,
                revision,
                ports,
                operation.Action,
                now,
                cancellationToken);
        }

        deployment.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "app.deployment.approved",
            actor.Id,
            actor.Name,
            "app_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new { operation = operation.Id, operation.Action }),
            actor.IpAddress,
            cancellationToken);

        await TryDispatchAsync(deployment.NodeId, cancellationToken);
        return AppDeploymentMapper.ToOperation(operation, []);
    }

    public async Task<AppDeploymentOperationSummary> RejectAsync(
        Guid operationId,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var operation = await LoadPendingAsync(operationId, cancellationToken);
        EnsureDifferentUser(operation, actor);

        var deployment = await LoadDeploymentAsync(operation.DeploymentId, cancellationToken);
        operation.Status = AppOperationStatuses.Rejected;
        operation.ApprovedByUserId = actor.Id;
        operation.ApprovedByName = actor.Name;
        operation.ApprovedAt = clock.UtcNow;
        operation.CompletedAt = clock.UtcNow;
        operation.Error = "审批被拒绝。";

        if (deployment.AppliedRevisionId is null
            && operation.Action == AppOperationActions.Install)
        {
            deployment.Status = AppDeploymentStatuses.Failed;
            deployment.Health = AppDeploymentHealths.Unknown;
        }

        deployment.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await NotifyLifecycleObserversAsync(deployment.Id, cancellationToken);

        await audit.WriteAsync(
            "app.deployment.rejected",
            actor.Id,
            actor.Name,
            "app_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new { operation = operation.Id, operation.Action }),
            actor.IpAddress,
            cancellationToken);

        return AppDeploymentMapper.ToOperation(operation, []);
    }

    private async Task<(AppDeploymentRevision Revision, IReadOnlyList<AppDeploymentPort> Ports)>
        BuildUpgradeAsync(
            AppDeployment deployment,
            AppDeploymentRevision? target,
            AppDeploymentOperationRequest request,
            int number,
            AppActor actor,
            CancellationToken cancellationToken)
    {
        if (request.PackageVersionId is null)
        {
            throw BusinessErrorException.Invalid("version_required", "升级必须指定目标应用包版本。");
        }

        var version = await LoadVersionAsync(request.PackageVersionId.Value, cancellationToken);
        if (version.PackageId != deployment.PackageId)
        {
            throw BusinessErrorException.Invalid("invalid_version", "目标版本不属于该应用包。");
        }

        var manifest = AppPackageManifestParser.Parse(version.ManifestJson);
        var targetVersion = target is null
            ? null
            : await db.AppPackageVersions
                .AsNoTracking()
                .Where(x => x.Id == target.PackageVersionId)
                .Select(x => x.Version)
                .FirstAsync(cancellationToken);

        if (targetVersion is not null
            && SemanticVersion.TryParse(targetVersion, out var current)
            && SemanticVersion.TryParse(version.Version, out var next)
            && next == current)
        {
            throw BusinessErrorException.Conflict("same_version", "目标版本与当前版本相同。");
        }

        var node = await LoadNodeAsync(deployment, cancellationToken);
        AppDeploymentService.EnsureConstraints(manifest, node);
        await planner.EnsureDependenciesAsync(manifest, deployment.NodeId, deployment.PackageId, cancellationToken);

        var (previousConfig, previousSecrets, previousPorts) =
            await PreviousInputsAsync(target, cancellationToken);

        var prepared = planner.PrepareNew(
            deployment,
            version,
            manifest,
            number,
            AppOperationActions.Upgrade,
            null,
            request.Config,
            request.Secrets,
            request.Ports,
            previousConfig,
            previousSecrets,
            previousPorts,
            actor,
            clock.UtcNow);

        return (prepared.Revision, prepared.Ports);
    }

    private async Task<(AppDeploymentRevision Revision, IReadOnlyList<AppDeploymentPort> Ports)>
        BuildReconfigureAsync(
            AppDeployment deployment,
            AppDeploymentRevision? target,
            AppDeploymentOperationRequest request,
            int number,
            AppActor actor,
            CancellationToken cancellationToken)
    {
        if (target is null)
        {
            throw BusinessErrorException.Conflict("no_target_revision", "部署没有目标修订，无法修改配置。");
        }

        var version = await LoadVersionAsync(target.PackageVersionId, cancellationToken);
        var manifest = AppPackageManifestParser.Parse(version.ManifestJson);
        var node = await LoadNodeAsync(deployment, cancellationToken);
        AppDeploymentService.EnsureConstraints(manifest, node);
        var (previousConfig, previousSecrets, previousPorts) =
            await PreviousInputsAsync(target, cancellationToken);

        var prepared = planner.PrepareNew(
            deployment,
            version,
            manifest,
            number,
            AppOperationActions.Reconfigure,
            null,
            request.Config,
            request.Secrets,
            request.Ports,
            previousConfig,
            previousSecrets,
            previousPorts,
            actor,
            clock.UtcNow);

        return (prepared.Revision, prepared.Ports);
    }

    private async Task<(AppDeploymentRevision Revision, IReadOnlyList<AppDeploymentPort> Ports)>
        BuildRollbackAsync(
            AppDeployment deployment,
            AppDeploymentOperationRequest request,
            int number,
            AppActor actor,
            CancellationToken cancellationToken)
    {
        if (request.TargetRevisionId is null)
        {
            throw BusinessErrorException.Invalid("revision_required", "回滚必须指定目标修订。");
        }

        var source = await db.AppDeploymentRevisions
                         .AsNoTracking()
                         .FirstOrDefaultAsync(
                             x => x.Id == request.TargetRevisionId.Value
                                  && x.DeploymentId == deployment.Id,
                             cancellationToken)
                     ?? throw BusinessErrorException.NotFound("目标修订");

        var version = await LoadVersionAsync(source.PackageVersionId, cancellationToken);
        var manifest = AppPackageManifestParser.Parse(version.ManifestJson);
        var node = await LoadNodeAsync(deployment, cancellationToken);
        AppDeploymentService.EnsureConstraints(manifest, node);
        await planner.EnsureDependenciesAsync(manifest, deployment.NodeId, deployment.PackageId, cancellationToken);

        var prepared = planner.PrepareRollback(
            deployment,
            source,
            version,
            manifest,
            number,
            actor,
            clock.UtcNow);

        return (prepared.Revision, prepared.Ports);
    }

    private async Task<(IReadOnlyDictionary<string, string> Config,
            IReadOnlyDictionary<string, string> Secrets,
            IReadOnlyList<AppPortAssignment> Ports)>
        PreviousInputsAsync(
            AppDeploymentRevision? target,
            CancellationToken cancellationToken)
    {
        if (target is null)
        {
            return (
                new Dictionary<string, string>(),
                new Dictionary<string, string>(),
                []);
        }

        var secrets = target.SecretsCiphertext.Length == 0
            ? new Dictionary<string, string>()
            : planner.UnprotectSecrets(target.SecretsCiphertext);
        return (
            AppDeploymentPlanner.DeserializeMap(target.ConfigJson),
            secrets,
            AppDeploymentPlanner.PortsFromRevision(target));
    }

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
        => AppDeploymentPlanner.PortsFromRevision(revision)
            .Select(x => new AppDeploymentPort
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deployment.Id,
                NodeId = deployment.NodeId,
                Protocol = x.Protocol,
                HostPort = x.HostPort,
                ContainerName = x.ContainerName,
                PortName = x.PortName,
                ContainerPort = x.ContainerPort,
            })
            .ToList();

    private async Task<AppPackageVersion> LoadVersionAsync(
        Guid versionId,
        CancellationToken cancellationToken)
        => await db.AppPackageVersions
               .AsNoTracking()
               .FirstOrDefaultAsync(x => x.Id == versionId, cancellationToken)
           ?? throw BusinessErrorException.NotFound("应用包版本");

    private async Task<AppNodePlacement> LoadNodeAsync(
        AppDeployment deployment,
        CancellationToken cancellationToken)
    {
        var node = await nodes.GetNodeAsync(deployment.NodeId, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("节点");

        if (node.MaintenanceMode)
        {
            throw BusinessErrorException.Conflict("node_maintenance", "节点处于维护状态，不能执行变更。");
        }

        return node;
    }

    private async Task<AppDeployment> LoadDeploymentAsync(
        Guid id,
        CancellationToken cancellationToken)
        => await db.AppDeployments
               .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("应用部署");

    private async Task<AppDeploymentOperation> LoadPendingAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var operation = await db.AppDeploymentOperations
                            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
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

    private static void EnsureDifferentUser(AppDeploymentOperation operation, AppActor actor)
    {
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
