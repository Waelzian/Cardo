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
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 对账：期望值是该部署 target_release_id 对应快照，不是草稿。
/// 只对 applied_release_id == target_release_id 的部署生成漂移报告；
/// 默认只告警，人工 reconcile 才重新 apply。
/// </summary>
public sealed class DriftService(
    CardoDbContext db,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    ApisixObservedReader observedReader,
    PluginPolicyService pluginPolicies,
    ClusterLeaseStore leases,
    AuditEventWriter audit,
    IClock clock,
    ILogger<DriftService> logger)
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

    /// <summary>后台轮询：无可视结果，失败只记日志。漂移读写也持有部署租约，避免与人工检查并发。</summary>
    public async Task PollAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var owner = $"drift-poll:{Guid.CreateVersion7()}";

        if (!await leases.TryAcquireAsync(deploymentId, owner, cancellationToken))
        {
            return;
        }

        try
        {
            var outcome = await PollCoreAsync(deploymentId, cancellationToken);

            if (!outcome.Ok && outcome.Error is not null)
            {
                logger.LogWarning("部署 {DeploymentId} 漂移轮询跳过：{Error}", deploymentId, outcome.Error);
            }
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            logger.LogWarning(ex, "部署 {DeploymentId} 漂移轮询读取 APISIX 失败。", deploymentId);
        }
        finally
        {
            await leases.ReleaseAsync(deploymentId, owner, CancellationToken.None);
        }
    }

    /// <summary>人工立即检查：返回本轮结果；发布、收敛或其他漂移检查占用时抛 409。</summary>
    public async Task<DriftCheckResponse> CheckAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "deployment_busy",
                "该网关有进行中的发布，请等待完成后再检查漂移。");
        }

        var owner = $"drift-check:{Guid.CreateVersion7()}";

        if (!await leases.TryAcquireAsync(deploymentId, owner, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "deployment_busy",
                "该网关正在被发布、收敛或其他漂移检查占用，请稍后重试。");
        }

        try
        {
            // 人工检查没有外部超时，可能超过 90 秒租约；期间必须持续续约，
            // 否则后台轮询会认为租约已过期并并发进入同一部署。
            using var renewalCts = new CancellationTokenSource();
            var renewal = Task.Run(async () =>
            {
                while (!renewalCts.IsCancellationRequested)
                {
                    try
                    {
                        await Task.Delay(TimeSpan.FromSeconds(30), renewalCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }

                    if (!await leases.RenewAsync(deploymentId, owner, CancellationToken.None))
                    {
                        return;
                    }
                }
            }, CancellationToken.None);

            try
            {
                var outcome = await PollCoreAsync(deploymentId, cancellationToken);

                return new DriftCheckResponse(
                    clock.UtcNow,
                    outcome.Ok,
                    outcome.HasDrift,
                    outcome.Summary,
                    outcome.Error);
            }
            finally
            {
                renewalCts.Cancel();

                try
                {
                    await renewal;
                }
                catch (Exception)
                {
                    // 续约任务自身的异常不应掩盖检查结果。
                }
            }
        }
        finally
        {
            await leases.ReleaseAsync(deploymentId, owner, CancellationToken.None);
        }
    }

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

    public async Task PersistObservedAsync(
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

    /// <summary>
    /// 剔除已处置项：处置按观测哈希绑定；哈希变化或处置过期/撤销后重新报告。
    /// </summary>
    private async Task<List<JsonObject>> SuppressDisposedAsync(
        Guid deploymentId,
        List<JsonObject> items,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return items;
        }

        var now = clock.UtcNow;
        var active = await db.DriftDispositions
            .Where(x => x.DeploymentId == deploymentId
                        && x.RevokedAt == null
                        && (x.ExpiresAt == null || x.ExpiresAt > now))
            .Select(x => new { x.Kind, x.ResourceId, x.ItemType, x.ObservedHash })
            .ToListAsync(cancellationToken);

        if (active.Count == 0)
        {
            return items;
        }

        var keys = active
            .Select(x => $"{x.Kind}:{x.ResourceId}:{x.ItemType}:{x.ObservedHash}")
            .ToHashSet(StringComparer.Ordinal);

        return items
            .Where(item => !keys.Contains(
                $"{item["kind"]?.GetValue<string>()}:{item["resourceId"]?.GetValue<string>()}"
                + $":{item["type"]?.GetValue<string>()}:{EffectiveHash(item)}"))
            .ToList();
    }

    /// <summary>观测哈希优先；缺失资源没有观测值时用期望哈希，配置变化后处置自然失效。</summary>
    public static string EffectiveHash(JsonObject item)
        => item["observedHash"]?.GetValue<string>()
           ?? item["expectedHash"]?.GetValue<string>()
           ?? string.Empty;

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
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            // 旧数据/损坏数据里的字段类型不符时按空列表降级，不能让列表接口 500。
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
            // 审计 detail 是 jsonb；漂移摘要必须序列化后写入，不能直接存纯文本。
            detail is null ? null : JsonSerializer.Serialize(new { summary = detail }),
            null,
            cancellationToken);
}
