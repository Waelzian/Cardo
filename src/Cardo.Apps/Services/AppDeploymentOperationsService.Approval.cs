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
    public async Task<AppDeploymentOperationSummary> ApproveAsync(
        Guid operationId,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var operation = await LoadPendingAsync(operationId, cancellationToken);
        await EnsureDifferentUserAsync(operation, actor, cancellationToken);

        var deployment = await LoadDeploymentAsync(operation.DeploymentId, cancellationToken);
        var revision = operation.RevisionId is null
            ? null
            : await db.AppDeploymentRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == operation.RevisionId && x.DeploymentId == deployment.Id,
                    cancellationToken);
        if (operation.RevisionId is not null && revision is null)
        {
            throw BusinessErrorException.Conflict("revision_missing", "操作目标修订不存在，请重新发起。");
        }

        await ValidateOperationPreconditionsAsync(deployment, operation, revision, cancellationToken);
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

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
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

            await transaction.CommitAsync(cancellationToken);
        }

        await TryDispatchAsync(deployment.NodeId, cancellationToken);
        return AppDeploymentMapper.ToOperation(operation, []);
    }

    public async Task<AppDeploymentOperationSummary> RejectAsync(
        Guid operationId,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var operation = await LoadPendingAsync(operationId, cancellationToken);
        await EnsureDifferentUserAsync(operation, actor, cancellationToken);

        var deployment = await LoadDeploymentAsync(operation.DeploymentId, cancellationToken);
        var now = clock.UtcNow;
        operation.Status = AppOperationStatuses.Rejected;
        operation.ApprovedByUserId = actor.Id;
        operation.ApprovedByName = actor.Name;
        operation.ApprovedAt = now;
        operation.CompletedAt = now;
        operation.Error = "审批被拒绝。";

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await state.RemoveUnusedRevisionAsync(operation, deployment, cancellationToken);
            if (deployment.AppliedRevisionId is null
                && operation.Action == AppOperationActions.Install)
            {
                deployment.Status = AppDeploymentStatuses.Failed;
                deployment.Health = AppDeploymentHealths.Unknown;
                await state.ReleaseDeploymentPortsAsync(deployment, cancellationToken);
            }

            deployment.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "app.deployment.rejected",
                actor.Id,
                actor.Name,
                "app_deployment",
                deployment.Id.ToString(),
                JsonSerializer.Serialize(new { operation = operation.Id, operation.Action }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        await NotifyLifecycleObserversAsync(deployment.Id, cancellationToken);

        return AppDeploymentMapper.ToOperation(operation, []);
    }

    private async Task ValidateOperationPreconditionsAsync(
        AppDeployment deployment,
        AppDeploymentOperation operation,
        AppDeploymentRevision? revision,
        CancellationToken cancellationToken)
    {
        var node = await LoadNodeAsync(
            deployment,
            cancellationToken,
            allowMaintenance: operation.Action is AppOperationActions.Stop or AppOperationActions.Remove);

        switch (operation.Action)
        {
            case AppOperationActions.Install:
            case AppOperationActions.Upgrade:
            case AppOperationActions.Reconfigure:
            case AppOperationActions.Rollback:
            {
                if (revision is null)
                {
                    throw BusinessErrorException.Conflict("revision_missing", "操作目标修订不存在。");
                }

                var verified = await verifier.LoadAsync(revision.PackageVersionId, cancellationToken);
                if (verified.Version.PackageId != deployment.PackageId || verified.Package.DeletedAt is not null)
                {
                    throw BusinessErrorException.Conflict("package_unavailable", "应用包或目标版本已不可用。");
                }

                EnsureManifestOnNode(verified.Manifest, node);
                await planner.EnsureDependenciesAsync(
                    verified.Manifest,
                    deployment.NodeId,
                    deployment.PackageId,
                    cancellationToken);
                break;
            }

        }

        if (operation.Action == AppOperationActions.Start)
        {
            if (deployment.TargetRevisionId is null)
            {
                throw BusinessErrorException.Conflict("target_missing", "部署没有目标修订。");
            }

            var target = await db.AppDeploymentRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    x => x.Id == deployment.TargetRevisionId && x.DeploymentId == deployment.Id,
                    cancellationToken)
                ?? throw BusinessErrorException.Conflict("target_missing", "部署目标修订不存在。");
            var verified = await verifier.LoadAsync(target.PackageVersionId, cancellationToken);
            EnsureManifestOnNode(verified.Manifest, node);
            await planner.EnsureDependenciesAsync(
                verified.Manifest,
                deployment.NodeId,
                deployment.PackageId,
                cancellationToken);
        }

        if (operation.Action == AppOperationActions.Remove)
        {
            var package = await db.AppPackages
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == deployment.PackageId, cancellationToken)
                ?? throw BusinessErrorException.NotFound("应用包");
            await planner.EnsureNotRequiredAsync(deployment, package.Slug, cancellationToken);
        }
    }
}
