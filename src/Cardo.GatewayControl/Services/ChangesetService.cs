using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 变更集是派生视图：当前草稿的管理状态 vs 该部署最近一次 converged 发布的 baseline。
/// 发布时会把当时的编译结果与 diff 冻结进发布记录。
/// </summary>
public sealed class ChangesetService(
    CardoDbContext db,
    GatewayCompilationService compilation)
{
    public async Task<ChangesetResponse> GetAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var compiled = await compilation.CompileAsync(deploymentId, cancellationToken);

        var baseRelease = await db.GatewayReleases
            .Where(x => x.DeploymentId == deploymentId && x.Status == ReleaseStatuses.Converged)
            .OrderByDescending(x => x.CompletedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var baseBaseline = "{}";
        Guid? baseReleaseId = null;
        long? baseVersion = null;

        if (baseRelease is not null)
        {
            baseReleaseId = baseRelease.Id;
            baseVersion = baseRelease.Version;

            var snapshot = await db.ConfigSnapshots
                .Where(x => x.Id == baseRelease.SnapshotId)
                .Select(x => x.Baseline)
                .FirstOrDefaultAsync(cancellationToken);

            if (snapshot is not null)
            {
                baseBaseline = snapshot;
            }
        }

        var items = ChangesetDiffer.Diff(baseBaseline, compiled.Baseline);

        return new ChangesetResponse(
            deploymentId,
            baseReleaseId,
            baseVersion,
            items.Count,
            compiled.Upstreams.Count,
            compiled.Routes.Count,
            compiled.Policies.Count,
            items,
            compiled.Blocking
                .Select(x => new CompileIssueResponse(x.Code, x.Message, x.Kind, x.ResourceId, x.ResourceName))
                .ToList(),
            compiled.Warnings);
    }

    public async Task<IReadOnlyList<ChangesetItem>> FreezeAsync(
        Guid deploymentId,
        string baseline,
        CancellationToken cancellationToken)
    {
        var baseRelease = await db.GatewayReleases
            .Where(x => x.DeploymentId == deploymentId && x.Status == ReleaseStatuses.Converged)
            .OrderByDescending(x => x.CompletedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (baseRelease?.SnapshotId is not { } snapshotId)
        {
            return ChangesetDiffer.Diff("{}", baseline);
        }

        var baseBaseline = await db.ConfigSnapshots
            .Where(x => x.Id == snapshotId)
            .Select(x => x.Baseline)
            .FirstOrDefaultAsync(cancellationToken);

        return ChangesetDiffer.Diff(baseBaseline ?? "{}", baseline);
    }
}
