using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 证书绑定终态回写：系统发布收敛后，仅当快照中 SSL 标签的材料版本与绑定定义哈希
/// 都与当前绑定一致时才置 applied；普通发布收敛后同样按标签校验手工证书绑定。
/// </summary>
public sealed class CertificateBindingSyncStatusService(
    CardoDbContext db,
    IClock clock,
    ILogger<CertificateBindingSyncStatusService> logger)
{
    public async Task<int> ApplyOutcomesAsync(CancellationToken cancellationToken)
    {
        var updated = await ApplySystemReleasesAsync(cancellationToken);
        updated += await ApplyPublishedSnapshotsAsync(cancellationToken);
        return updated;
    }

    private async Task<int> ApplySystemReleasesAsync(CancellationToken cancellationToken)
    {
        var bindings = await db.GatewayCertificateBindings
            .Where(x => x.SyncReleaseId != null)
            .ToListAsync(cancellationToken);

        if (bindings.Count == 0)
        {
            return 0;
        }

        var releaseIds = bindings
            .Select(x => x.SyncReleaseId!.Value)
            .Distinct()
            .ToList();

        var releases = await db.GatewayReleases
            .Where(x => releaseIds.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.SnapshotId,
                x.Status,
                x.FailureSummary,
            })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var updated = 0;

        foreach (var binding in bindings)
        {
            if (!releases.TryGetValue(binding.SyncReleaseId!.Value, out var release)
                || !ReleaseStatuses.IsTerminal(release.Status))
            {
                continue;
            }

            var now = clock.UtcNow;

            if (release.Status == ReleaseStatuses.Converged)
            {
                var state = release.SnapshotId is { } snapshotId
                    ? await ReadAppliedStateAsync(snapshotId, binding.Id, cancellationToken)
                    : default;

                if (state.Version is null
                    || state.Version < binding.MaterialVersion
                    || !string.Equals(
                        state.ConfigHash,
                        CertificateBindingSslCompiler.ConfigHash(binding),
                        StringComparison.Ordinal))
                {
                    binding.Status = CertificateBindingStatuses.Pending;
                    binding.LastError = "系统发布快照与当前证书绑定不一致，等待重新推送。";
                }
                else
                {
                    binding.Status = CertificateBindingStatuses.Applied;
                    binding.AppliedMaterialVersion = Math.Max(binding.AppliedMaterialVersion, state.Version.Value);
                    binding.LastError = null;
                }
            }
            else
            {
                var error = string.IsNullOrWhiteSpace(release.FailureSummary)
                    ? $"证书系统发布 {release.Id} 未收敛（{release.Status}）。"
                    : release.FailureSummary!;

                binding.Status = CertificateBindingStatuses.Failed;
                binding.LastError = Truncate(error);

                logger.LogWarning(
                    "证书绑定 {BindingId} 的系统发布 {ReleaseId} 未收敛：{Status}。",
                    binding.Id,
                    release.Id,
                    release.Status);
            }

            binding.SyncReleaseId = null;
            binding.UpdatedAt = now;
            updated++;
        }

        if (updated > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return updated;
    }

    private async Task<int> ApplyPublishedSnapshotsAsync(CancellationToken cancellationToken)
    {
        var bindings = await db.GatewayCertificateBindings
            .Where(x => x.SyncReleaseId == null
                        && x.Status == CertificateBindingStatuses.Pending)
            .ToListAsync(cancellationToken);

        if (bindings.Count == 0)
        {
            return 0;
        }

        var deploymentIds = bindings.Select(x => x.DeploymentId).Distinct().ToList();
        var appliedSnapshots = await LoadAppliedSnapshotsAsync(deploymentIds, cancellationToken);
        var updated = 0;

        foreach (var binding in bindings)
        {
            if (!appliedSnapshots.TryGetValue(binding.DeploymentId, out var resources))
            {
                continue;
            }

            var state = ReadAppliedState(resources, binding.Id);

            if (state.Version is null
                || state.Version < binding.MaterialVersion
                || !string.Equals(
                    state.ConfigHash,
                    CertificateBindingSslCompiler.ConfigHash(binding),
                    StringComparison.Ordinal))
            {
                continue;
            }

            binding.Status = CertificateBindingStatuses.Applied;
            binding.AppliedMaterialVersion = Math.Max(binding.AppliedMaterialVersion, state.Version.Value);
            binding.LastError = null;
            binding.UpdatedAt = clock.UtcNow;
            updated++;
        }

        if (updated > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return updated;
    }

    private async Task<Dictionary<Guid, List<SnapshotResource>>> LoadAppliedSnapshotsAsync(
        IReadOnlyCollection<Guid> deploymentIds,
        CancellationToken cancellationToken)
    {
        var applied = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => deploymentIds.Contains(x.Id) && x.AppliedReleaseId != null)
            .Select(x => new { x.Id, ReleaseId = x.AppliedReleaseId!.Value })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<Guid, List<SnapshotResource>>();

        if (applied.Count == 0)
        {
            return result;
        }

        var releaseIds = applied.Select(x => x.ReleaseId).Distinct().ToList();

        var snapshots = await db.GatewayReleases
            .AsNoTracking()
            .Where(x => releaseIds.Contains(x.Id))
            .Select(x => new { x.Id, x.SnapshotId })
            .ToDictionaryAsync(x => x.Id, x => x.SnapshotId, cancellationToken);

        var snapshotIds = snapshots.Values.Distinct().ToList();

        var resources = await db.SnapshotResources
            .AsNoTracking()
            .Where(x => snapshotIds.Contains(x.SnapshotId) && x.Kind == SnapshotResourceKinds.Ssl)
            .ToListAsync(cancellationToken);

        foreach (var deployment in applied)
        {
            if (!snapshots.TryGetValue(deployment.ReleaseId, out var snapshotId))
            {
                continue;
            }

            result[deployment.Id] = resources
                .Where(x => x.SnapshotId == snapshotId)
                .ToList();
        }

        return result;
    }

    private async Task<(int? Version, string? ConfigHash)> ReadAppliedStateAsync(
        Guid snapshotId,
        Guid bindingId,
        CancellationToken cancellationToken)
    {
        var resource = await db.SnapshotResources
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.SnapshotId == snapshotId
                     && x.Kind == SnapshotResourceKinds.Ssl
                     && x.ResourceId == bindingId.ToString(),
                cancellationToken);

        return resource is null ? default : ReadAppliedState([resource], bindingId);
    }

    private static (int? Version, string? ConfigHash) ReadAppliedState(
        IEnumerable<SnapshotResource> resources,
        Guid bindingId)
    {
        var resource = resources.FirstOrDefault(x => x.ResourceId == bindingId.ToString());

        if (resource is null)
        {
            return default;
        }

        try
        {
            var labels = JsonNode.Parse(resource.Body)?["labels"];
            var versionText = labels?[CertificateBindingSslCompiler.MaterialVersionLabel]?.GetValue<string>();
            var configHash = labels?[CertificateBindingSslCompiler.ConfigHashLabel]?.GetValue<string>();
            int? version = int.TryParse(versionText, out var parsed) ? parsed : null;
            return (version, configHash);
        }
        catch (Exception)
        {
            return default;
        }
    }

    private static string Truncate(string value)
        => value.Length <= 1000 ? value : value[..1000];
}
