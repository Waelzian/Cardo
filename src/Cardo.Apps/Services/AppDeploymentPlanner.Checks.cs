using System.Text.Json;
using System.Text.RegularExpressions;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentPlanner
{
    public async Task EnsurePortsAvailableAsync(
        Guid nodeId,
        IReadOnlyList<AppDeploymentPort> ports,
        Guid? excludeDeploymentId,
        CancellationToken cancellationToken)
    {
        if (ports.Count == 0)
        {
            return;
        }

        var keys = ports.Select(x => (x.Protocol, x.HostPort)).ToHashSet();
        var rows = await db.AppDeploymentPorts
            .AsNoTracking()
            .Where(x => x.NodeId == nodeId)
            .Where(x => excludeDeploymentId == null || x.DeploymentId != excludeDeploymentId)
            .ToListAsync(cancellationToken);

        var conflicts = rows
            .Where(x => keys.Contains((x.Protocol, x.HostPort)))
            .Select(x => $"{x.Protocol}/{x.HostPort}")
            .Distinct()
            .ToList();

        if (conflicts.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "port_conflict",
                $"节点端口已被占用：{string.Join('、', conflicts)}。",
                new Dictionary<string, object?> { ["ports"] = conflicts });
        }
    }

    public async Task EnsureDependenciesAsync(
        AppPackageManifest manifest,
        Guid nodeId,
        Guid packageId,
        CancellationToken cancellationToken)
    {
        if (manifest.Spec.DependsOn.Count == 0)
        {
            return;
        }

        var running = await db.AppDeployments
            .AsNoTracking()
            .Where(x => x.NodeId == nodeId
                        && x.DeletedAt == null
                        && x.Status == AppDeploymentStatuses.Running
                        && x.PackageId != packageId)
            .Join(
                db.AppPackages.AsNoTracking(),
                d => d.PackageId,
                p => p.Id,
                (d, p) => p.Slug)
            .ToListAsync(cancellationToken);

        var missing = manifest.Spec.DependsOn
            .Where(x => !running.Contains(x, StringComparer.Ordinal))
            .ToList();

        if (missing.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "dependency_not_running",
                $"同节点缺少运行中的依赖：{string.Join('、', missing)}。",
                new Dictionary<string, object?> { ["missing"] = missing });
        }
    }

    public async Task EnsureNotRequiredAsync(
        AppDeployment deployment,
        string packageSlug,
        CancellationToken cancellationToken)
    {
        var peers = await db.AppDeployments
            .AsNoTracking()
            .Where(x => x.NodeId == deployment.NodeId
                        && x.Id != deployment.Id
                        && x.DeletedAt == null
                        && (x.Status == AppDeploymentStatuses.Running
                            || x.Status == AppDeploymentStatuses.Deploying
                            || x.Status == AppDeploymentStatuses.PendingApproval))
            .ToListAsync(cancellationToken);

        foreach (var peer in peers)
        {
            var peerVersion = await AppliedOrTargetVersionAsync(peer, cancellationToken);
            if (peerVersion is null)
            {
                continue;
            }

            var peerManifest = AppPackageManifestParser.Parse(peerVersion.ManifestJson);
            if (peerManifest.Spec.DependsOn.Contains(packageSlug, StringComparer.Ordinal))
            {
                throw BusinessErrorException.Conflict(
                    "dependency_in_use",
                    $"应用部署 {peer.Name} 仍依赖 {packageSlug}；请先停止或删除依赖方。");
            }
        }
    }

    private async Task<AppPackageVersion?> AppliedOrTargetVersionAsync(
        AppDeployment deployment,
        CancellationToken cancellationToken)
    {
        var revisionId = deployment.AppliedRevisionId ?? deployment.TargetRevisionId;
        if (revisionId is null)
        {
            return null;
        }

        var packageVersionId = await db.AppDeploymentRevisions
            .AsNoTracking()
            .Where(x => x.Id == revisionId && x.DeploymentId == deployment.Id)
            .Select(x => (Guid?)x.PackageVersionId)
            .FirstOrDefaultAsync(cancellationToken);
        return packageVersionId is null
            ? null
            : await db.AppPackageVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == packageVersionId, cancellationToken);
    }
}
