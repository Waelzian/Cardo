using System.Text.Json;
using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 备份恢复：校验格式/校验和/引用/冲突后，创建一个新部署并写入模型与密文。
/// 内部 ID 全部重映射；受管资源 ID 同时映射资源补丁引用；不自动发布。
/// </summary>
public sealed partial class DeploymentRestoreService(
    CardoDbContext db,
    DeploymentService deployments,
    ICertificateQuery certificateQuery,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<RestorePreviewResponse> PreviewAsync(
        RestoreDeploymentRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await BuildPlanAsync(request, cancellationToken);
        return new RestorePreviewResponse(
            plan.Conflicts.Count == 0,
            plan.Counts,
            plan.Conflicts,
            plan.Warnings);
    }

    public async Task<RestoreResultResponse> RestoreAsync(
        RestoreDeploymentRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var plan = await BuildPlanAsync(request, cancellationToken);

        if (plan.Conflicts.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "restore_conflict",
                string.Join("；", plan.Conflicts));
        }

        var now = clock.UtcNow;
        Guid deploymentId = Guid.Empty;

        // 创建部署、凭据、审计与模型写入放在同一事务：进程在提交前崩溃不会留下空部署。
        // DeploymentService/AuditEventWriter 使用同一请求作用域的 CardoDbContext，自动加入本事务。
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                var summary = await deployments.CreateAsync(
                    new CreateDeploymentRequest(
                        request.Name,
                        request.AdminUrl,
                        request.DataPlaneUrl,
                        request.AdminKey,
                        request.ViewerKey,
                        await NextSortOrderAsync(cancellationToken)),
                    actor,
                    cancellationToken);

                deploymentId = summary.Id;

                var ids = new RestoreIds(deploymentId, plan.SourceDeploymentId);
                WriteModel(plan.Model, plan.ExcludedCertificates, ids, deploymentId, actor.Id, now);

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);

                // 回滚不会清空 EF 变更跟踪器；不清空的话，后续保存会把已回滚的实体重新插入。
                db.ChangeTracker.Clear();
                throw;
            }
        }

        try
        {
            // 设置从备份恢复；发布前不改动目标实例。
            await db.GatewayDeployments
                .Where(x => x.Id == deploymentId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.IdentityMode, plan.IdentityMode)
                        .SetProperty(x => x.UnsafePluginsEnabled, plan.UnsafePluginsEnabled)
                        .SetProperty(x => x.NativeResourcesEnabled, plan.NativeResourcesEnabled)
                        .SetProperty(x => x.PluginInstallationsEnabled, plan.PluginInstallationsEnabled)
                        .SetProperty(x => x.UpdatedAt, now),
                    cancellationToken);

            await audit.WriteAsync(
                "gateway.deployment.restored",
                actor.Id,
                actor.Name,
                "gateway_deployment",
                deploymentId.ToString(),
                JsonSerializer.Serialize(new
                {
                    source_deployment_id = plan.SourceDeploymentId,
                    checksum = plan.Checksum,
                    counts = plan.Counts,
                }),
                actor.IpAddress,
                cancellationToken);
        }
        catch
        {
            // 提交后失败：回滚已不可能，软删刚创建的部署并清理凭据，保持“恢复要么完整、要么不存在”。
            db.ChangeTracker.Clear();
            var deployment = await db.GatewayDeployments
                .FirstOrDefaultAsync(x => x.Id == deploymentId, CancellationToken.None);

            if (deployment is not null)
            {
                deployment.DeletedAt = clock.UtcNow;
                await db.DeploymentCredentials
                    .Where(x => x.DeploymentId == deploymentId)
                    .ExecuteDeleteAsync(CancellationToken.None);
                await db.SaveChangesAsync(CancellationToken.None);
            }

            throw;
        }

        return new RestoreResultResponse(deploymentId, plan.Counts, plan.Warnings);
    }
}
