using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentDispatcher
{
    public async Task ExpireApprovalsAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var expired = await db.AppDeploymentOperations
            .Where(x => x.Status == AppOperationStatuses.PendingApproval
                        && x.ExpiresAt != null
                        && x.ExpiresAt < now)
            .Take(50)
            .ToListAsync(cancellationToken);

        foreach (var operation in expired)
        {
            var deployment = await db.AppDeployments
                .FirstOrDefaultAsync(x => x.Id == operation.DeploymentId, cancellationToken);

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            operation.Status = AppOperationStatuses.Rejected;
            operation.CompletedAt = now;
            operation.Error = "审批已过期。";

            if (deployment is not null)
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
            }

            await db.SaveChangesAsync(cancellationToken);
            await WriteTimeoutAuditAsync(
                "app.deployment.approval_expired",
                operation.DeploymentId,
                operation.Id,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    public async Task TimeoutRunningAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var cutoff = now.AddMinutes(-options.Value.EffectiveOperationTimeoutMinutes);
        var stale = await db.AppDeploymentOperations
            .Where(x => x.Status == AppOperationStatuses.Running
                        && x.StartedAt != null
                        && x.StartedAt < cutoff)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var operation in stale)
        {
            var deployment = await db.AppDeployments
                .FirstOrDefaultAsync(x => x.Id == operation.DeploymentId, cancellationToken);
            if (deployment is null)
            {
                continue;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            operation.Status = AppOperationStatuses.Failed;
            operation.CompletedAt = now;
            operation.Error = "部署操作超时，未收到代理结果。";
            deployment.Status = AppDeploymentStatuses.Failed;
            deployment.Health = AppDeploymentHealths.Unknown;
            if (operation.Action is not (AppOperationActions.Start or AppOperationActions.Stop
                or AppOperationActions.Restart or AppOperationActions.Remove)
                && operation.RevisionId != deployment.AppliedRevisionId)
            {
                await state.RestoreAppliedStateAsync(deployment, now, cancellationToken);
            }

            deployment.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await WriteTimeoutAuditAsync(
                "app.deployment.timeout",
                operation.DeploymentId,
                operation.Id,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    public async Task TimeoutQueuedAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var cutoff = now.AddMinutes(-options.Value.EffectiveOperationTimeoutMinutes);
        var stale = await db.AppDeploymentOperations
            .Where(x => x.Status == AppOperationStatuses.Queued
                        && x.StartedAt == null
                        && x.CreatedAt < cutoff)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var operation in stale)
        {
            var deployment = await db.AppDeployments
                .FirstOrDefaultAsync(x => x.Id == operation.DeploymentId, cancellationToken);
            if (deployment is null)
            {
                continue;
            }

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            operation.Status = AppOperationStatuses.Failed;
            operation.CompletedAt = now;
            operation.Error = "部署操作排队超时，未下发到节点。";
            if (operation.Action is not (AppOperationActions.Start or AppOperationActions.Stop
                or AppOperationActions.Restart or AppOperationActions.Remove))
            {
                await state.RestoreAppliedStateAsync(deployment, now, cancellationToken);
            }

            if (deployment.AppliedRevisionId is null && operation.Action == AppOperationActions.Install)
            {
                await state.ReleaseDeploymentPortsAsync(deployment, cancellationToken);
            }

            deployment.Status = await RestoreRestingStatusAsync(deployment, cancellationToken);
            deployment.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await WriteTimeoutAuditAsync(
                "app.deployment.queue_timeout",
                operation.DeploymentId,
                operation.Id,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private async Task WriteTimeoutAuditAsync(
        string action,
        Guid deploymentId,
        Guid operationId,
        CancellationToken cancellationToken)
        => await audit.WriteAsync(
            action,
            null,
            "system",
            "app_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { operation = operationId }),
            null,
            cancellationToken);

    private async Task<string> RestoreRestingStatusAsync(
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
