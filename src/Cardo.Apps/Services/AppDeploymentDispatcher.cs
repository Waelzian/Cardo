using System.Text.Json;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Apps.Services;

/// <summary>
/// 部署操作下发：条件领取 queued → running，渲染运行时计划并经 Node Agent 控制流发送。
/// 失败时回退 queued，由后台泵或代理重连补发；发送结果由 <see cref="AppDeploymentResultService"/> 回写。
/// </summary>
public sealed partial class AppDeploymentDispatcher(
    CardoDbContext db,
    AppDeploymentPlanner planner,
    AppDeploymentStateService state,
    AppArtifactService artifacts,
    INodeAgentGateway gateway,
    AuditEventWriter audit,
    IClock clock,
    IOptions<AppStoreOptions> options,
    ILogger<AppDeploymentDispatcher> logger)
{
    public async Task DispatchQueuedAsync(Guid? nodeId, CancellationToken cancellationToken)
    {
        var ids = await db.AppDeploymentOperations
            .AsNoTracking()
            .Where(x => x.Status == AppOperationStatuses.Queued)
            .Where(x => nodeId == null
                        || db.AppDeployments.Any(d => d.Id == x.DeploymentId && d.NodeId == nodeId))
            .OrderBy(x => x.CreatedAt)
            .Take(20)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        foreach (var id in ids)
        {
            await DispatchOneAsync(id, cancellationToken);
        }
    }

    public async Task DispatchOneAsync(Guid operationId, CancellationToken cancellationToken)
    {
        var claimed = await db.AppDeploymentOperations
            .Where(x => x.Id == operationId && x.Status == AppOperationStatuses.Queued)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, AppOperationStatuses.Running)
                    .SetProperty(x => x.StartedAt, clock.UtcNow),
                cancellationToken);

        if (claimed == 0)
        {
            return;
        }

        var operation = await db.AppDeploymentOperations
            .AsNoTracking()
            .FirstAsync(x => x.Id == operationId, cancellationToken);
        var deployment = await db.AppDeployments
            .FirstOrDefaultAsync(x => x.Id == operation.DeploymentId && x.DeletedAt == null, cancellationToken);

        if (deployment is null)
        {
            await FailLocalAsync(operation, "部署已删除。", cancellationToken);
            return;
        }

        string planJson;
        try
        {
            planJson = BuildPlan(operation, deployment);
        }
        catch (Exception ex)
        {
            await FailLocalAsync(operation, ex.Message, cancellationToken);
            return;
        }

        if (operation.Action is not (AppOperationActions.Start or AppOperationActions.Stop
            or AppOperationActions.Restart or AppOperationActions.Remove))
        {
            deployment.Status = AppDeploymentStatuses.Deploying;
        }
        else if (operation.Action == AppOperationActions.Remove)
        {
            deployment.Status = AppDeploymentStatuses.Removing;
        }

        deployment.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        var message = new Cardo.Agent.V1.ServerMessage
        {
            ApplyAppPlan = new Cardo.Agent.V1.ApplyAppPlan
            {
                DeploymentId = deployment.Id.ToString(),
                OperationId = operation.Id.ToString(),
                RevisionId = operation.RevisionId?.ToString() ?? string.Empty,
                Action = operation.Action switch
                {
                    AppOperationActions.Start => "start",
                    AppOperationActions.Stop => "stop",
                    AppOperationActions.Restart => "restart",
                    AppOperationActions.Remove => "remove",
                    _ => "apply",
                },
                PlanJson = planJson,
                TimeoutSeconds = options.Value.EffectiveOperationTimeoutMinutes * 60,
                PurgeVolumes = operation.PurgeVolumes,
            },
        };

        try
        {
            await gateway.SendAppPlanAsync(deployment.NodeId, message, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "下发应用部署 {DeploymentId} 操作 {OperationId} 失败，回退排队。",
                deployment.Id,
                operation.Id);

            await db.AppDeploymentOperations
                .Where(x => x.Id == operation.Id && x.Status == AppOperationStatuses.Running)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, AppOperationStatuses.Queued)
                        .SetProperty(x => x.StartedAt, (DateTimeOffset?)null),
                    cancellationToken);
        }
    }

    private string BuildPlan(AppDeploymentOperation operation, AppDeployment deployment)
    {
        if (operation.Action is AppOperationActions.Start or AppOperationActions.Stop
            or AppOperationActions.Restart or AppOperationActions.Remove)
        {
            return string.Empty;
        }

        if (operation.RevisionId is null)
        {
            throw new InvalidOperationException("部署操作缺少目标修订。");
        }

        var revision = db.AppDeploymentRevisions
            .AsNoTracking()
            .FirstOrDefault(x => x.Id == operation.RevisionId.Value)
            ?? throw new InvalidOperationException("目标修订不存在。");

        var config = AppDeploymentPlanner.DeserializeMap(revision.ConfigJson);
        var secrets = revision.SecretsCiphertext.Length == 0
            ? new Dictionary<string, string>()
            : planner.UnprotectSecrets(revision.SecretsCiphertext);

        return AppPlanRenderer.Render(revision.PlanTemplateJson, config, secrets, artifacts.SignUrl);
    }

    private async Task FailLocalAsync(
        AppDeploymentOperation operation,
        string error,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var deployment = await db.AppDeployments
            .FirstOrDefaultAsync(x => x.Id == operation.DeploymentId, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        operation.Status = AppOperationStatuses.Failed;
        operation.Error = error;
        operation.CompletedAt = now;
        if (deployment is not null)
        {
            if (operation.Action is not (AppOperationActions.Start or AppOperationActions.Stop
                or AppOperationActions.Restart or AppOperationActions.Remove))
            {
                await state.RestoreAppliedStateAsync(deployment, now, cancellationToken);
                if (deployment.AppliedRevisionId is null)
                {
                    await state.ReleaseDeploymentPortsAsync(deployment, cancellationToken);
                }
            }

            deployment.Status = AppDeploymentStatuses.Failed;
            deployment.Health = AppDeploymentHealths.Unknown;
            deployment.UpdatedAt = now;
        }

        db.AppDeploymentOperations.Update(operation);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "app.deployment.failed",
            null,
            "system",
            "app_deployment",
            operation.DeploymentId.ToString(),
            JsonSerializer.Serialize(new { operation = operation.Id, error }),
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
