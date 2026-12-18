using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentResultService
{
    private async Task QueueAutoRollbackAsync(
        AppDeployment deployment,
        Guid revisionId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            var rollback = new AppDeploymentOperation
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deployment.Id,
                RevisionId = revisionId,
                Action = AppOperationActions.Rollback,
                Status = AppOperationStatuses.Queued,
                RequestedByName = "system",
                CreatedAt = now,
            };

            await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
            {
                deployment.Status = AppDeploymentStatuses.Deploying;
                deployment.UpdatedAt = now;
                db.AppDeploymentOperations.Add(rollback);
                await db.SaveChangesAsync(cancellationToken);
                await audit.WriteAsync(
                    "app.deployment.rollback_queued",
                    null,
                    "system",
                    "app_deployment",
                    deployment.Id.ToString(),
                    JsonSerializer.Serialize(new { operation = rollback.Id, revision = revisionId }),
                    null,
                    cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            await dispatcher.DispatchQueuedAsync(deployment.NodeId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "应用部署 {DeploymentId} 自动回滚下发失败，等待后台补发。", deployment.Id);
        }
    }

    private void ApplySuccess(
        AppDeployment deployment,
        AppDeploymentOperation operation,
        IReadOnlyList<Cardo.Agent.V1.AppContainerState> containers,
        DateTimeOffset now)
    {
        var states = containers
            .Select(x => new AppContainerState(
                x.Name,
                x.ContainerId,
                x.State,
                string.IsNullOrWhiteSpace(x.Health) ? null : x.Health,
                x.Image,
                x.StartedAtUnix > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(x.StartedAtUnix)
                    : null))
            .ToList();

        deployment.Health = HealthOf(containers);
        deployment.LastCheckedAt = now;
        deployment.LastCheckJson = AppDeploymentMapper.SerializeCheck(
            new AppCheckResponse(
                now,
                true,
                "代理已应用目标修订。",
                null,
                states,
                []));

        switch (operation.Action)
        {
            case AppOperationActions.Remove:
                deployment.Status = AppDeploymentStatuses.Removed;
                deployment.Health = AppDeploymentHealths.Unknown;
                deployment.DeletedAt = now;
                db.AppDeploymentPorts
                    .Where(x => x.DeploymentId == deployment.Id)
                    .ExecuteDelete();
                break;

            case AppOperationActions.Stop:
                deployment.Status = AppDeploymentStatuses.Stopped;
                break;

            case AppOperationActions.Start:
                deployment.Status = AppDeploymentStatuses.Running;
                break;

            case AppOperationActions.Restart:
                // 重启不改变目标修订，只刷新运行状态与容器观测时间。
                deployment.Status = AppDeploymentStatuses.Running;
                break;

            default:
                deployment.Status = AppDeploymentStatuses.Running;
                deployment.AppliedRevisionId = operation.RevisionId;
                break;
        }
    }

    private static string HealthOf(IReadOnlyList<Cardo.Agent.V1.AppContainerState> containers)
    {
        if (containers.Count == 0)
        {
            return AppDeploymentHealths.Unknown;
        }

        if (containers.Any(x =>
                string.Equals(x.Health, "unhealthy", StringComparison.Ordinal)
                || string.Equals(x.Health, "starting", StringComparison.Ordinal)))
        {
            return AppDeploymentHealths.Degraded;
        }

        return containers.All(x => string.Equals(x.State, "running", StringComparison.Ordinal))
            ? AppDeploymentHealths.Healthy
            : AppDeploymentHealths.Degraded;
    }

    private static DateTimeOffset ToOffset(long unixSeconds, DateTimeOffset fallback)
        => unixSeconds > 0 ? DateTimeOffset.FromUnixTimeSeconds(unixSeconds) : fallback;

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
