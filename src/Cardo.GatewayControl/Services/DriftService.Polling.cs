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

public sealed partial class DriftService
{
    private async Task<DriftPollOutcome> PollCoreAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
            .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken);

        if (deployment is null || deployment.TargetReleaseId is null)
        {
            return new DriftPollOutcome(false, false, null, "该网关没有目标发布。");
        }

        if (deployment.TargetReleaseId != deployment.AppliedReleaseId)
        {
            // 未收敛不是“没有漂移”：写一条 open 报告，避免 target 卡住后永久静默。
            await UpsertUnconvergedAsync(deployment, cancellationToken);
            return new DriftPollOutcome(
                true,
                true,
                "目标发布尚未收敛（target != applied）。",
                null);
        }

        var snapshot = await (
                from release in db.GatewayReleases
                join snapshotRow in db.ConfigSnapshots on release.SnapshotId equals snapshotRow.Id
                where release.Id == deployment.TargetReleaseId
                select new { Snapshot = snapshotRow, release.Id })
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshot is null)
        {
            return new DriftPollOutcome(false, false, null, "目标发布的快照不存在。");
        }

        var resources = await db.SnapshotResources
            .Where(x => x.SnapshotId == snapshot.Snapshot.Id)
            .ToListAsync(cancellationToken);

        var keys = await credentials.FindAsync(deploymentId, cancellationToken);
        if (keys is null)
        {
            return new DriftPollOutcome(false, false, null, "凭据缺失或无法解密。");
        }

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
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
            // 不可达不是"没有漂移"；记录原因，保留上一次报告。
            return new DriftPollOutcome(false, false, null, ex.Message);
        }

        var expected = BuildExpected(resources);
        var items = Compare(expected, observed);
        items = await SuppressDisposedAsync(deploymentId, items, cancellationToken);

        await PersistObservedAsync(deploymentId, observed, cancellationToken);
        await UpsertReportAsync(deployment, snapshot.Snapshot, expected, items, cancellationToken);

        return new DriftPollOutcome(
            true,
            items.Count > 0,
            items.Count > 0 ? Summarize(items) : "未发现漂移。",
            null);
    }

    private sealed record DriftPollOutcome(
        bool Ok,
        bool HasDrift,
        string? Summary,
        string? Error);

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
}
