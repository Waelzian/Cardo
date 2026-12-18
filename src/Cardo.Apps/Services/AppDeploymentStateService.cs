using Cardo.Data;
using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

/// <summary>部署修订号与目标/端口状态的一致性工具，供请求、审批、失败回写与后台泵共用。</summary>
public sealed class AppDeploymentStateService(CardoDbContext db)
{
    public async Task<int> NextRevisionNumberAsync(Guid deploymentId, CancellationToken cancellationToken)
        => (await db.AppDeploymentRevisions
                .AsNoTracking()
                .Where(x => x.DeploymentId == deploymentId)
                .MaxAsync(x => (int?)x.Number, cancellationToken)
            ?? 0) + 1;

    public IReadOnlyList<AppDeploymentPort> BuildPorts(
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

    /// <summary>把目标修订与端口占用恢复到最近一次成功应用的修订。</summary>
    public async Task RestoreAppliedStateAsync(
        AppDeployment deployment,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (deployment.AppliedRevisionId is not { } appliedId)
        {
            return;
        }

        var revision = await db.AppDeploymentRevisions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == appliedId && x.DeploymentId == deployment.Id,
                cancellationToken);
        if (revision is null)
        {
            return;
        }

        deployment.TargetRevisionId = appliedId;
        deployment.UpdatedAt = now;
        await db.AppDeploymentPorts
            .Where(x => x.DeploymentId == deployment.Id)
            .ExecuteDeleteAsync(cancellationToken);
        db.AppDeploymentPorts.AddRange(BuildPorts(deployment, revision));
    }

    /// <summary>删除未成为目标/已应用修订的待审批修订，释放修订号。</summary>
    public async Task RemoveUnusedRevisionAsync(
        AppDeploymentOperation operation,
        AppDeployment deployment,
        CancellationToken cancellationToken)
    {
        if (operation.RevisionId is not { } revisionId)
        {
            return;
        }

        if (deployment.TargetRevisionId == revisionId || deployment.AppliedRevisionId == revisionId)
        {
            return;
        }

        var revision = await db.AppDeploymentRevisions
            .FirstOrDefaultAsync(
                x => x.Id == revisionId && x.DeploymentId == deployment.Id,
                cancellationToken);
        if (revision is null)
        {
            operation.RevisionId = null;
            return;
        }

        db.AppDeploymentRevisions.Remove(revision);
        operation.RevisionId = null;
    }

    public async Task ReleaseDeploymentPortsAsync(
        AppDeployment deployment,
        CancellationToken cancellationToken)
    {
        await db.AppDeploymentPorts
            .Where(x => x.DeploymentId == deployment.Id)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
