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

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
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

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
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
}
