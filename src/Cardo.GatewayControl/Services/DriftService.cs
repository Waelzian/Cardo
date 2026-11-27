using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 对账：期望值是该部署 target_release_id 对应快照，不是草稿。
/// 只对 applied_release_id == target_release_id 的部署生成漂移报告；
/// 默认只告警，人工 reconcile 才重新 apply。
/// </summary>
public sealed class DriftService(
    CardoDbContext db,
    DeploymentCredentialStore credentials,
    ApisixObservedReader observedReader,
    PluginPolicyService pluginPolicies,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<DriftReportResponse>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        var convergence = await ConvergenceStateAsync(deploymentId, cancellationToken);
        var source = db.DriftReports.Where(x => x.DeploymentId == deploymentId);
        var total = await source.CountAsync(cancellationToken);
        var reports = await source
            .OrderByDescending(x => x.DetectedAt)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<DriftReportResponse>(
            reports.Select(x => ToResponse(x, convergence)).ToList(),
            total);
    }

    public async Task<DriftReportResponse> GetAsync(
        Guid deploymentId,
        Guid reportId,
        CancellationToken cancellationToken)
    {
        var report = await db.DriftReports
                         .FirstOrDefaultAsync(
                             x => x.Id == reportId && x.DeploymentId == deploymentId,
                             cancellationToken)
                     ?? throw BusinessErrorException.NotFound("漂移报告");

        var convergence = await ConvergenceStateAsync(deploymentId, cancellationToken);
        return ToResponse(report, convergence);
    }

    /// <summary>轮询单个部署；无活跃租约时由后台任务调用。</summary>
    public async Task PollAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
            .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken);

        if (deployment is null || deployment.TargetReleaseId is null)
        {
            return;
        }

        if (deployment.TargetReleaseId != deployment.AppliedReleaseId)
        {
            // 未收敛不是“没有漂移”：写一条 open 报告，避免 target 卡住后永久静默。
            await UpsertUnconvergedAsync(deployment, cancellationToken);
            return;
        }

        var snapshot = await (
                from release in db.GatewayReleases
                join snapshotRow in db.ConfigSnapshots on release.SnapshotId equals snapshotRow.Id
                where release.Id == deployment.TargetReleaseId
                select new { Snapshot = snapshotRow, release.Id })
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshot is null)
        {
            return;
        }

        var resources = await db.SnapshotResources
            .Where(x => x.SnapshotId == snapshot.Snapshot.Id)
            .ToListAsync(cancellationToken);

        var keys = await credentials.FindAsync(deploymentId, cancellationToken);
        if (keys is null)
        {
            return;
        }

        var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
        Dictionary<string, ObservedState> observed;

        try
        {
            observed = await observedReader.ReadAsync(
                connection,
                deploymentId,
                await pluginPolicies.GetSchemaSetAsync(deploymentId, cancellationToken),
                cancellationToken);
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            return;
        }

        var expected = BuildExpected(resources);
        var items = Compare(expected, observed);

        await PersistObservedAsync(deploymentId, observed, cancellationToken);
        await UpsertReportAsync(deployment, snapshot.Snapshot, expected, items, cancellationToken);
    }

    private async Task UpsertUnconvergedAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        var open = await db.DriftReports
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deployment.Id && x.Status == DriftReportStatuses.Open,
                cancellationToken);

        var items = new JsonArray
        {
            new JsonObject
            {
                ["kind"] = "release",
                ["resourceId"] = deployment.TargetReleaseId?.ToString(),
                ["type"] = DriftItemTypes.Modified,
                ["expectedHash"] = null,
                ["observedHash"] = null,
            },
        };
        var summary = "目标发布尚未收敛（target != applied）。";

        if (open is null)
        {
            db.DriftReports.Add(new DriftReport
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deployment.Id,
                ReleaseId = deployment.TargetReleaseId,
                Status = DriftReportStatuses.Open,
                DetectedAt = clock.UtcNow,
                Summary = summary,
                Items = items.ToJsonString(),
            });
        }
        else
        {
            open.ReleaseId = deployment.TargetReleaseId;
            open.Summary = summary;
            open.Items = items.ToJsonString();
            open.DetectedAt = clock.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task UpsertReportAsync(
        GatewayDeployment deployment,
        ConfigSnapshot snapshot,
        IReadOnlyDictionary<string, (JsonNode Body, string Hash)> expected,
        List<JsonObject> items,
        CancellationToken cancellationToken)
    {
        var open = await db.DriftReports
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deployment.Id && x.Status == DriftReportStatuses.Open,
                cancellationToken);

        if (items.Count == 0)
        {
            if (open is not null)
            {
                open.Status = DriftReportStatuses.Resolved;
                open.ResolvedAt = clock.UtcNow;
                open.Summary = "漂移已恢复。";
                await db.SaveChangesAsync(cancellationToken);
                await WriteAuditAsync("gateway.drift.resolved", deployment.Id, null, cancellationToken);
            }

            return;
        }

        var summary = Summarize(items);

        if (open is null)
        {
            open = new DriftReport
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deployment.Id,
                ReleaseId = deployment.TargetReleaseId,
                Status = DriftReportStatuses.Open,
                DetectedAt = clock.UtcNow,
                Summary = summary,
                Items = new JsonArray(items.Select(x => (JsonNode)x.DeepClone()).ToArray()).ToJsonString(),
            };

            db.DriftReports.Add(open);
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync("gateway.drift.detected", deployment.Id, summary, cancellationToken);
            return;
        }

        open.ReleaseId = deployment.TargetReleaseId;
        open.Summary = summary;
        open.Items = new JsonArray(items.Select(x => (JsonNode)x.DeepClone()).ToArray()).ToJsonString();
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task PersistObservedAsync(
        Guid deploymentId,
        IReadOnlyDictionary<string, ObservedState> observed,
        CancellationToken cancellationToken)
    {
        var existing = await db.ObservedResources
            .Where(x => x.DeploymentId == deploymentId)
            .ToDictionaryAsync(x => ApisixObservedReader.Key(x.Kind, x.ResourceId), cancellationToken);

        var now = clock.UtcNow;

        foreach (var pair in observed)
        {
            if (existing.Remove(pair.Key, out var row))
            {
                row.Body = pair.Value.Body.ToJsonString();
                row.Hash = ResourceNormalizer.Hash(pair.Value.Body);
                row.ModifiedIndex = pair.Value.ModifiedIndex;
                row.ObservedAt = now;
                continue;
            }

            db.ObservedResources.Add(new ObservedResource
            {
                DeploymentId = deploymentId,
                Kind = pair.Value.Kind,
                ResourceId = pair.Value.ResourceId,
                Body = pair.Value.Body.ToJsonString(),
                Hash = ResourceNormalizer.Hash(pair.Value.Body),
                ModifiedIndex = pair.Value.ModifiedIndex,
                ObservedAt = now,
            });
        }

        db.ObservedResources.RemoveRange(existing.Values);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Dictionary<string, (JsonNode Body, string Hash)> BuildExpected(
        IReadOnlyList<SnapshotResource> resources)
    {
        var result = new Dictionary<string, (JsonNode, string)>(StringComparer.Ordinal);

        foreach (var resource in resources)
        {
            try
            {
                var body = JsonNode.Parse(resource.Body);
                if (body is not null)
                {
                    result[ApisixObservedReader.Key(resource.Kind, resource.ResourceId)] =
                        (body, resource.Hash);
                }
            }
            catch (JsonException)
            {
                // 快照损坏由 reconcile 报告；漂移比较跳过该资源。
            }
        }

        return result;
    }

    private static List<JsonObject> Compare(
        IReadOnlyDictionary<string, (JsonNode Body, string Hash)> expected,
        IReadOnlyDictionary<string, ObservedState> observed)
    {
        var items = new List<JsonObject>();

        foreach (var pair in expected)
        {
            var (kind, resourceId) = SplitKey(pair.Key);

            if (!observed.TryGetValue(pair.Key, out var current))
            {
                items.Add(Item(kind, resourceId, current: null, DriftItemTypes.Missing, pair.Value.Hash));
                continue;
            }

            if (!ApisixVerification.MatchesManaged(pair.Value.Body, current.Body))
            {
                items.Add(Item(kind, resourceId, current, DriftItemTypes.Modified, pair.Value.Hash));
            }
        }

        foreach (var pair in observed.Where(x => !expected.ContainsKey(x.Key)))
        {
            var kind = pair.Value.Kind;
            items.Add(new JsonObject
            {
                ["kind"] = kind,
                ["resourceId"] = pair.Value.ResourceId,
                ["type"] = DriftItemTypes.Orphan,
                ["expectedHash"] = null,
                ["observedHash"] = ResourceNormalizer.Hash(pair.Value.Body),
                ["modifiedIndex"] = pair.Value.ModifiedIndex,
            });
        }

        return items;
    }

    private static JsonObject Item(
        string kind,
        string resourceId,
        ObservedState? current,
        string type,
        string expectedHash)
        => new()
        {
            ["kind"] = kind,
            ["resourceId"] = resourceId,
            ["type"] = type,
            ["expectedHash"] = expectedHash,
            ["observedHash"] = current is null ? null : ResourceNormalizer.Hash(current.Body),
            ["modifiedIndex"] = current?.ModifiedIndex,
        };

    private static (string Kind, string ResourceId) SplitKey(string key)
    {
        var index = key.IndexOf(':');
        return index < 0
            ? (key, string.Empty)
            : (key[..index], key[(index + 1)..]);
    }

    private static string Summarize(IReadOnlyCollection<JsonObject> items)
    {
        var missing = items.Count(x => x["type"]?.GetValue<string>() == DriftItemTypes.Missing);
        var modified = items.Count(x => x["type"]?.GetValue<string>() == DriftItemTypes.Modified);
        var orphan = items.Count(x => x["type"]?.GetValue<string>() == DriftItemTypes.Orphan);
        return $"{items.Count} 项漂移：{modified} 修改、{missing} 缺失、{orphan} 孤儿。";
    }

    private async Task<string> ConvergenceStateAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .Select(x => new { x.TargetReleaseId, x.AppliedReleaseId })
            .FirstOrDefaultAsync(cancellationToken);

        return deployment is not null
               && deployment.TargetReleaseId is not null
               && deployment.TargetReleaseId == deployment.AppliedReleaseId
            ? "converged"
            : "pending";
    }

    private static DriftReportResponse ToResponse(DriftReport report, string convergence)
        => new(
            report.Id,
            report.DeploymentId,
            report.ReleaseId,
            report.Status,
            report.DetectedAt,
            report.ResolvedAt,
            report.Summary,
            ParseItems(report.Items),
            convergence);

    private static IReadOnlyList<DriftItemResponse> ParseItems(string json)
    {
        try
        {
            return (JsonNode.Parse(json) as JsonArray ?? [])
                .OfType<JsonObject>()
                .Select(x => new DriftItemResponse(
                    x["kind"]?.GetValue<string>() ?? string.Empty,
                    x["resourceId"]?.GetValue<string>() ?? string.Empty,
                    x["type"]?.GetValue<string>() ?? string.Empty,
                    x["expectedHash"]?.GetValue<string>(),
                    x["observedHash"]?.GetValue<string>(),
                    x["modifiedIndex"]?.GetValue<long>()))
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private Task WriteAuditAsync(
        string action,
        Guid deploymentId,
        string? detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            null,
            null,
            "gateway_deployment",
            deploymentId.ToString(),
            detail,
            null,
            cancellationToken);
}
