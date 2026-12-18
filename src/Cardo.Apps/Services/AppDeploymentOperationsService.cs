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
public sealed partial class AppDeploymentOperationsService(
    CardoDbContext db,
    AppDeploymentPlanner planner,
    AppDeploymentStateService state,
    AppPackageVersionVerifier verifier,
    NodeSandboxPolicy sandbox,
    AppDeploymentDispatcher dispatcher,
    INodeDirectory nodes,
    AuditEventWriter audit,
    IClock clock,
    IOptions<AppStoreOptions> options,
    IEnvironmentContext envContext,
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
        if (!AppOperationActions.IsValid(action)
            || action is AppOperationActions.Install or AppOperationActions.Check)
        {
            throw BusinessErrorException.Invalid("invalid_action", "不支持的生命周期动作。");
        }

        if (await HasActiveOperationAsync(deploymentId, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "operation_in_progress",
                "该部署已有进行中的操作，请等待结束。");
        }

        _ = await LoadNodeAsync(
            deployment,
            cancellationToken,
            allowMaintenance: action is AppOperationActions.Stop or AppOperationActions.Remove);
        var targetRevision = deployment.TargetRevisionId is null
            ? null
            : await db.AppDeploymentRevisions
                .AsNoTracking()
                .FirstAsync(x => x.Id == deployment.TargetRevisionId, cancellationToken);

        AppDeploymentRevision? newRevision = null;
        IReadOnlyList<AppDeploymentPort> newPorts = [];
        var nextNumber = await state.NextRevisionNumberAsync(deployment.Id, cancellationToken);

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

                if (targetRevision is not null)
                {
                    var verified = await verifier.LoadAsync(targetRevision.PackageVersionId, cancellationToken);
                    var node = await LoadNodeAsync(deployment, cancellationToken);
                    EnsureManifestOnNode(verified.Manifest, node);
                    await planner.EnsureDependenciesAsync(
                        verified.Manifest,
                        deployment.NodeId,
                        deployment.PackageId,
                        cancellationToken);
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

        if (newRevision is not null)
        {
            await planner.EnsurePortsAvailableAsync(
                deployment.NodeId,
                newPorts,
                deployment.Id,
                cancellationToken);
        }

        var now = clock.UtcNow;
        var isSystem = await ResolveSystemFlagAsync(
            package,
            targetRevision,
            action == AppOperationActions.Upgrade ? request.PackageVersionId : null,
            cancellationToken);
        var requiresApproval = isSystem
                               || (envContext.IsResolved
                                   && envContext.RequireApprovalForDeploy
                                   && action is AppOperationActions.Install
                                       or AppOperationActions.Upgrade
                                       or AppOperationActions.Rollback
                                       or AppOperationActions.Remove);
        var status = requiresApproval ? AppOperationStatuses.PendingApproval : AppOperationStatuses.Queued;

        var operation = new AppDeploymentOperation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            RevisionId = newRevision?.Id,
            Action = action,
            Status = status,
            RequestedByUserId = actor.Id,
            RequestedByName = actor.Name,
            ExpiresAt = requiresApproval ? now.AddHours(options.Value.ApprovalExpiryHours) : null,
            PurgeVolumes = action == AppOperationActions.Remove && request.PurgeVolumes,
            CreatedAt = now,
        };

        if (newRevision is not null)
        {
            db.AppDeploymentRevisions.Add(newRevision);
        }

        db.AppDeploymentOperations.Add(operation);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            if (!requiresApproval)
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

            await transaction.CommitAsync(cancellationToken);
        }

        if (status == AppOperationStatuses.Queued)
        {
            await TryDispatchAsync(deployment.NodeId, cancellationToken);
        }

        return AppDeploymentMapper.ToOperation(operation, []);
    }
}
