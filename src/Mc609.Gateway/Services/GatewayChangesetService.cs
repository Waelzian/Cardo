using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;
using Mc609.Gateway.Stores;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Gateway.Services;

/// <summary>
/// 变更集计算：草稿（管理表当前值）相对发布基线的派生差异、连带影响清单与发布前校验。
/// 每次调用实时计算，不缓存；发布流程复用同一结果冻结进发布记录。
/// </summary>
public sealed class GatewayChangesetService(
    Mc609DbContext db,
    GatewayConfigCompiler compiler,
    GatewaySnapshotStore snapshots,
    ILogger<GatewayChangesetService> logger)
{
    public async Task<GatewayChangesetResult> BuildAsync(CancellationToken cancellationToken)
    {
        var baselineRecord = await LoadBaselineRecordAsync(cancellationToken);
        var baseline = baselineRecord is null
            ? new GatewayBaselineDocument()
            : GatewayBaselineJson.Deserialize(baselineRecord.BaselineJson);

        var applications = await db.GatewayApplications.AsNoTracking().ToListAsync(cancellationToken);
        var routes = await db.GatewayRoutes.AsNoTracking().ToListAsync(cancellationToken);
        var clusters = await db.GatewayClusters.AsNoTracking().ToListAsync(cancellationToken);
        var destinations = await db.GatewayDestinations.AsNoTracking().ToListAsync(cancellationToken);

        var issues = await ValidateWholeModelAsync(applications, routes, clusters, destinations, cancellationToken);

        string draftHash = string.Empty;
        GatewaySnapshotDocument? draftPayload = null;
        try
        {
            var compiled = await compiler.CompileAsync(
                new GatewayCompileInput(applications, routes, clusters, destinations),
                cancellationToken);
            draftHash = compiled.Hash;
            draftPayload = compiled.Document;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "草稿编译失败，变更集在降级模式下展示。");
            issues = new GatewayChangesetIssues(
                issues.Blocking.Append(new GatewayValidationIssue(
                    "compile", null, null, $"草稿编译失败：{TrimMessage(ex)}", "修复草稿后再发布。")).ToList(),
                issues.Warnings);
        }

        var live = await snapshots.ReadPublishedAsync(cancellationToken);
        var liveIds = GatewayPayloadIds.From(live is null ? null : ParsePayload(live.Payload));
        var draftIds = GatewayPayloadIds.From(draftPayload);
        var payloadUnchanged = live is not null
            && draftHash.Length > 0
            && live.Hash == draftHash
            && live.SchemaVersion == GatewaySnapshotDocument.CurrentSchemaVersion
            && live.YarpVersion == GatewayYarpVersion.Value;

        var changes = GatewayChangesetDiff.Compute(
            baseline, applications, routes, clusters, destinations, liveIds, draftIds);
        var affected = ComputeAffected(changes, baseline, routes, clusters, applications, destinations);

        var rollbackRecord = await db.GatewayPublishRecords
            .AsNoTracking()
            .Where(x => x.Source == GatewayPublishSources.Rollback)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.PreviousVersion, x.Version })
            .FirstOrDefaultAsync(cancellationToken);

        return new GatewayChangesetResult(
            baselineRecord?.Version,
            live?.Version ?? 0,
            baselineRecord is not null,
            payloadUnchanged,
            rollbackRecord?.PreviousVersion,
            rollbackRecord?.Version,
            changes,
            affected,
            issues);
    }

    /// <summary>发布前全模型校验：阻断项针对将进入快照的启用链，提醒项针对停用对象上的脏引用。</summary>
    private async Task<GatewayChangesetIssues> ValidateWholeModelAsync(
        IReadOnlyList<GatewayApplication> applications,
        IReadOnlyList<GatewayRoute> routes,
        IReadOnlyList<GatewayCluster> clusters,
        IReadOnlyList<GatewayDestination> destinations,
        CancellationToken cancellationToken)
    {
        var blocking = new List<GatewayValidationIssue>();
        var warnings = new List<GatewayValidationIssue>();

        var appsById = applications.ToDictionary(x => x.Id);
        var clustersById = clusters.ToDictionary(x => x.Id);
        var enabledDestCount = destinations
            .Where(x => x.Enabled)
            .GroupBy(x => x.ClusterId)
            .ToDictionary(g => g.Key, g => g.Count());

        var resourcesByIdentifier = (await db.OidcResources.AsNoTracking().ToListAsync(cancellationToken))
            .Where(x => x.Identifier is not null)
            .GroupBy(x => x.Identifier!)
            .ToDictionary(g => g.Key, g => g.First());
        var scopesByResourceId = (await db.OidcScopes.AsNoTracking().ToListAsync(cancellationToken))
            .Where(x => x.ResourceId.HasValue)
            .GroupBy(x => x.ResourceId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Name).ToHashSet(StringComparer.Ordinal));

        foreach (var route in routes)
        {
            var chainOk = route.Enabled
                && appsById.TryGetValue(route.ApplicationId, out var app) && app.Enabled
                && clustersById.TryGetValue(route.ClusterId, out var cluster) && cluster.Enabled
                && enabledDestCount.TryGetValue(route.ClusterId, out var destCount) && destCount > 0;

            if (!chainOk)
            {
                CollectStaleReferences(route, appsById, clustersById, resourcesByIdentifier, warnings);
                continue;
            }

            if (route.Protection != GatewayProtections.Bearer)
            {
                continue;
            }

            var identifier = route.ResourceIdentifier!;
            if (!resourcesByIdentifier.TryGetValue(identifier, out var resource))
            {
                blocking.Add(Issue(route, $"路由「{route.Name}」引用的业务资源 {identifier} 已不存在。",
                    "停用该路由或重建资源后再发布。"));
                continue;
            }

            if (!resource.Enabled)
            {
                blocking.Add(Issue(route, $"路由「{route.Name}」引用的业务资源 {identifier} 已停用。",
                    "停用该路由或恢复资源后再发布。"));
                continue;
            }

            var allowed = scopesByResourceId.TryGetValue(resource.Id, out var set)
                ? set
                : new HashSet<string>(StringComparer.Ordinal);
            var invalidScopes = route.RequiredScopes
                .Where(scope => !allowed.Contains(scope))
                .ToList();
            if (invalidScopes.Count > 0)
            {
                blocking.Add(Issue(route,
                    $"路由「{route.Name}」的必需 Scope {string.Join("、", invalidScopes)} 不属于所选资源或已被删除。",
                    "在路由中移除这些 Scope，或恢复对应 Scope 后再发布。"));
            }
        }

        return new GatewayChangesetIssues(blocking, warnings);
    }

    private static void CollectStaleReferences(
        GatewayRoute route,
        Dictionary<Guid, GatewayApplication> appsById,
        Dictionary<Guid, GatewayCluster> clustersById,
        Dictionary<string, OidcResource> resourcesByIdentifier,
        List<GatewayValidationIssue> warnings)
    {
        var stale = new List<string>();

        if (!appsById.TryGetValue(route.ApplicationId, out _) || !appsById[route.ApplicationId].Enabled)
        {
            stale.Add("所属应用");
        }

        if (!clustersById.TryGetValue(route.ClusterId, out var cluster) || !cluster.Enabled)
        {
            stale.Add("上游集群");
        }

        if (route.Protection == GatewayProtections.Bearer
            && route.ResourceIdentifier is not null
            && (!resourcesByIdentifier.TryGetValue(route.ResourceIdentifier, out var resource) || !resource.Enabled))
        {
            stale.Add("业务资源");
        }

        if (stale.Count > 0)
        {
            warnings.Add(Issue(route,
                $"停用路由「{route.Name}」引用的{string.Join("、", stale)}已失效，重新启用前需修复。",
                "启用前修复引用，或直接删除该路由。"));
        }
    }

    private static GatewayValidationIssue Issue(GatewayRoute route, string message, string hint)
        => new("route", route.Id, route.Name, message, hint);

    private static string TrimMessage(Exception ex)
        => ex.Message.Length > 200 ? ex.Message[..200] + "…" : ex.Message;

    private Task<GatewayPublishRecord?> LoadBaselineRecordAsync(CancellationToken cancellationToken)
        => db.GatewayPublishRecords
            .AsNoTracking()
            .Where(x => x.Status == GatewayPublishStatuses.Adopted
                        || x.Status == GatewayPublishStatuses.Published)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private static GatewaySnapshotDocument? ParsePayload(string payload)
    {
        try
        {
            return GatewaySnapshotJson.Deserialize(payload);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>连带影响：变更未触及、但引用关系使其受影响的路由。集群与其目标实例合并归因。</summary>
    private static List<GatewayAffectedEntry> ComputeAffected(
        IReadOnlyList<GatewayChangeEntry> changes,
        GatewayBaselineDocument baseline,
        IReadOnlyList<GatewayRoute> routes,
        IReadOnlyList<GatewayCluster> clusters,
        IReadOnlyList<GatewayApplication> applications,
        IReadOnlyList<GatewayDestination> destinations)
    {
        var clusterNames = clusters.ToDictionary(x => x.Id, x => x.Name);
        var appNames = applications.ToDictionary(x => x.Id, x => x.Name);
        var destinationClusterIds = destinations.ToDictionary(x => x.Id, x => x.ClusterId);
        var baselineDestinationClusterIds = baseline.Destinations.ToDictionary(x => x.Id, x => x.ClusterId);

        var affectedClusterIds = new HashSet<Guid>();
        var affectedApplicationIds = new HashSet<Guid>();
        foreach (var change in changes)
        {
            switch (change.Kind)
            {
                case "cluster" when change.Operation != "added":
                    affectedClusterIds.Add(change.Id);
                    break;
                case "destination":
                    if (!destinationClusterIds.TryGetValue(change.Id, out var clusterId)
                        && !baselineDestinationClusterIds.TryGetValue(change.Id, out clusterId))
                    {
                        break;
                    }

                    if (clusterId != Guid.Empty)
                    {
                        affectedClusterIds.Add(clusterId);
                    }

                    break;
                case "application" when change.Operation == "updated":
                    affectedApplicationIds.Add(change.Id);
                    break;
            }
        }

        var affected = new Dictionary<Guid, GatewayAffectedEntry>();
        foreach (var route in routes)
        {
            string? reason = null;
            if (affectedClusterIds.Contains(route.ClusterId))
            {
                var clusterName = clusterNames.GetValueOrDefault(route.ClusterId, "?");
                reason = $"因集群「{clusterName}」变更受影响";
            }
            else if (affectedApplicationIds.Contains(route.ApplicationId))
            {
                var appName = appNames.GetValueOrDefault(route.ApplicationId, "?");
                reason = $"因应用「{appName}」变更受影响";
            }

            if (reason is null || affected.ContainsKey(route.Id))
            {
                continue;
            }

            affected[route.Id] = new GatewayAffectedEntry(
                "route",
                route.Id,
                route.Name,
                route.DisplayName,
                appNames.GetValueOrDefault(route.ApplicationId, "?"),
                reason);
        }

        return affected.Values.OrderBy(x => x.Name, StringComparer.Ordinal).ToList();
    }
}
