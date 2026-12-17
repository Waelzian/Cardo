using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Apps.Services;

/// <summary>把 Agent 的部署结果回写到操作、部署状态与步骤；重复/过期结果直接忽略。</summary>
public sealed class AppDeploymentResultService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock,
    IEnumerable<IAppDeploymentLifecycleObserver> lifecycleObservers,
    ILogger<AppDeploymentResultService> logger)
{
    public async Task HandleAsync(
        Guid serverId,
        Cardo.Agent.V1.AppPlanResult result,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(result.OperationId, out var operationId))
        {
            return;
        }

        var operation = await db.AppDeploymentOperations
            .FirstOrDefaultAsync(x => x.Id == operationId, cancellationToken);
        if (operation is null || operation.Status != AppOperationStatuses.Running)
        {
            return;
        }

        var deployment = await db.AppDeployments
            .FirstOrDefaultAsync(x => x.Id == operation.DeploymentId, cancellationToken);
        if (deployment is null || deployment.NodeId != serverId)
        {
            return;
        }

        await db.AppDeploymentSteps
            .Where(x => x.OperationId == operation.Id)
            .ExecuteDeleteAsync(cancellationToken);

        var now = clock.UtcNow;
        var steps = result.Steps
            .OrderBy(x => x.Sequence)
            .Select(x => new AppDeploymentStep
            {
                Id = Guid.CreateVersion7(),
                OperationId = operation.Id,
                Sequence = x.Sequence,
                Phase = Trim(x.Phase, 40) ?? "unknown",
                Status = Trim(x.Status, 20) ?? "unknown",
                Message = Trim(x.Message, 2000),
                StartedAt = ToOffset(x.StartedAtUnix, now),
                CompletedAt = x.CompletedAtUnix > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(x.CompletedAtUnix)
                    : null,
            })
            .ToList();
        db.AppDeploymentSteps.AddRange(steps);

        operation.CompletedAt = now;

        if (result.Success)
        {
            operation.Status = AppOperationStatuses.Succeeded;
            operation.Error = null;
            ApplySuccess(deployment, operation, result.Containers, now);
        }
        else
        {
            operation.Status = AppOperationStatuses.Failed;
            operation.Error = Trim(
                string.IsNullOrWhiteSpace(result.ErrorCode)
                    ? result.ErrorMessage
                    : $"{result.ErrorCode}: {result.ErrorMessage}",
                2000);

            if (operation.Action is not (AppOperationActions.Stop or AppOperationActions.Start
                or AppOperationActions.Restart or AppOperationActions.Remove))
            {
                deployment.Status = AppDeploymentStatuses.Failed;
                deployment.Health = AppDeploymentHealths.Unknown;
            }
        }

        deployment.UpdatedAt = now;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                result.Success ? "app.deployment.applied" : "app.deployment.failed",
                null,
                "system",
                "app_deployment",
                deployment.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    operation = operation.Id,
                    operation.Action,
                    success = result.Success,
                    error = operation.Error,
                }),
                null,
                cancellationToken,
                result: result.Success ? "success" : "failure");

            await transaction.CommitAsync(cancellationToken);
        }

        await NotifyLifecycleObserversAsync(deployment.Id, cancellationToken);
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

        if (containers.Any(x => string.Equals(x.Health, "unhealthy", StringComparison.Ordinal)))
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

    /// <summary>通知部署状态观察者；失败只记录，不影响应用操作结果。</summary>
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

/// <summary>Apps 对 ServerControl 的结果/恢复桥接。</summary>
public sealed class AppDeploymentBridge(
    AppDeploymentResultService results,
    AppDeploymentDispatcher dispatcher) : Cardo.ServerControl.Contracts.IAppDeploymentBridge
{
    public Task HandlePlanResultAsync(
        Guid serverId,
        Cardo.Agent.V1.AppPlanResult result,
        CancellationToken cancellationToken)
        => results.HandleAsync(serverId, result, cancellationToken);

    public Task HandleInspectionResultAsync(
        Guid serverId,
        Cardo.Agent.V1.AppInspectionResult result,
        CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task ResumeAsync(Guid serverId, CancellationToken cancellationToken)
        => dispatcher.DispatchQueuedAsync(serverId, cancellationToken);
}
