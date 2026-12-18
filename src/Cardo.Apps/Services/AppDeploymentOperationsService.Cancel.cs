using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentOperationsService
{
    /// <summary>取消尚未下发的待审批或排队操作，并恢复原目标修订与端口占用。</summary>
    public async Task<AppDeploymentOperationSummary> CancelAsync(
        Guid operationId,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var operation = await db.AppDeploymentOperations
                            .FirstOrDefaultAsync(x => x.Id == operationId, cancellationToken)
                        ?? throw BusinessErrorException.NotFound("部署操作");
        if (operation.Status is not (AppOperationStatuses.PendingApproval or AppOperationStatuses.Queued))
        {
            throw BusinessErrorException.Conflict(
                "operation_not_cancellable",
                "只有待审批或排队中的操作可以取消。");
        }

        var deployment = await LoadDeploymentAsync(operation.DeploymentId, cancellationToken);
        var now = clock.UtcNow;
        var revisionId = operation.RevisionId;
        operation.Status = AppOperationStatuses.Rejected;
        operation.CompletedAt = now;
        operation.Error = "操作已取消。";

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        if (operation.Action == AppOperationActions.Install && deployment.AppliedRevisionId is null)
        {
            deployment.Status = AppDeploymentStatuses.Failed;
            deployment.Health = AppDeploymentHealths.Unknown;
            await state.ReleaseDeploymentPortsAsync(deployment, cancellationToken);
        }
        else if (revisionId is not null && deployment.TargetRevisionId == revisionId)
        {
            await state.RestoreAppliedStateAsync(deployment, now, cancellationToken);
            await state.RemoveUnusedRevisionAsync(operation, deployment, cancellationToken);
            deployment.Status = await ResolveRestingStatusAsync(deployment, cancellationToken);
        }
        else
        {
            await state.RemoveUnusedRevisionAsync(operation, deployment, cancellationToken);
            if (deployment.Status == AppDeploymentStatuses.Removing
                && operation.Action == AppOperationActions.Remove)
            {
                deployment.Status = await ResolveRestingStatusAsync(deployment, cancellationToken);
            }
            else if (deployment.Status == AppDeploymentStatuses.Deploying
                     && revisionId is null)
            {
                deployment.Status = await ResolveRestingStatusAsync(deployment, cancellationToken);
            }
        }

        deployment.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "app.deployment.cancelled",
            actor.Id,
            actor.Name,
            "app_deployment",
            deployment.Id.ToString(),
            JsonSerializer.Serialize(new { operation = operation.Id, operation.Action }),
            actor.IpAddress,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        await NotifyLifecycleObserversAsync(deployment.Id, cancellationToken);
        return AppDeploymentMapper.ToOperation(operation, []);
    }

    private async Task<string> ResolveRestingStatusAsync(
        AppDeployment deployment,
        CancellationToken cancellationToken)
    {
        if (deployment.AppliedRevisionId is null)
        {
            return AppDeploymentStatuses.Failed;
        }

        var lastAction = await db.AppDeploymentOperations
            .AsNoTracking()
            .Where(x => x.DeploymentId == deployment.Id && x.Status == AppOperationStatuses.Succeeded)
            .OrderByDescending(x => x.CompletedAt)
            .ThenByDescending(x => x.CreatedAt)
            .Select(x => x.Action)
            .FirstOrDefaultAsync(cancellationToken);

        return string.Equals(lastAction, AppOperationActions.Stop, StringComparison.Ordinal)
            ? AppDeploymentStatuses.Stopped
            : AppDeploymentStatuses.Running;
    }
}
