using System.Text.Json;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;
using Mc609.Gateway.Stores;
using Mc609.Platform;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Gateway.Services;

/// <summary>
/// 发布与回滚编排：冻结差异 → 全模型校验 → 编译 → 快照 → 切 pointer → 发布记录 →
/// 等待 YARP 确认。回滚只做 pointer 回退与记录，不改管理表。
/// </summary>
public sealed class GatewayPublishService(
    Mc609DbContext db,
    GatewayChangesetService changesetService,
    GatewayConfigCompiler compiler,
    GatewayConfigPublisher publisher,
    GatewayRuntimeReloader reloader,
    GatewayPublishedPointerStore pointerStore,
    GatewayConfigurationStatus runtimeStatus,
    AuditLogWriter audit,
    IClock clock,
    ILogger<GatewayPublishService> logger)
{
    public async Task<GatewayPublishOutcome> PublishAsync(
        string? note,
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        GatewayPublishRecord record;
        string baselineJson;
        long publishedVersion;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0})",
                new object[] { Mc609AdvisoryLocks.Configuration },
                cancellationToken);

            var applications = await db.GatewayApplications.AsNoTracking().ToListAsync(cancellationToken);
            var routes = await db.GatewayRoutes.AsNoTracking().ToListAsync(cancellationToken);
            var clusters = await db.GatewayClusters.AsNoTracking().ToListAsync(cancellationToken);
            var destinations = await db.GatewayDestinations.AsNoTracking().ToListAsync(cancellationToken);

            await EnsureBaselineCoreAsync(applications, routes, clusters, destinations, actor.Id, cancellationToken);
            baselineJson = GatewayBaselineJson.Serialize(
                GatewayBaselineDocument.FromEntities(applications, routes, clusters, destinations));

            var cs = await changesetService.BuildAsync(cancellationToken);
            if (cs.Changes.Count == 0)
            {
                throw BusinessErrorException.Invalid(
                    "publish_no_changes",
                    "草稿与运行中配置一致，没有需要发布的变更。");
            }

            if (cs.Validation.Blocking.Count > 0)
            {
                await WriteBlockedRecordAsync(cs, baselineJson, actor, "发布被阻断", cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                throw BusinessErrorException.Invalid(
                    "gateway_validation_failed",
                    SummarizeIssues(cs.Validation.Blocking));
            }

            GatewayCompileResult compiled;
            try
            {
                compiled = await compiler.CompileAsync(
                    new GatewayCompileInput(applications, routes, clusters, destinations),
                    cancellationToken);
            }
            catch (Exception ex)
            {
                await WriteBlockedRecordAsync(
                    cs, baselineJson, actor, "发布被阻断（编译失败）", cancellationToken, ex);
                await transaction.CommitAsync(cancellationToken);
                throw BusinessErrorException.Invalid(
                    "gateway_validation_failed",
                    $"草稿编译失败：{TrimMessage(ex)}");
            }

            var pointerBefore = await pointerStore.ReadVersionAsync(cancellationToken);
            var publishResult = await publisher.PublishAsync(
                compiled, actor.Id, GatewayPublishSources.Publish, note, cancellationToken);
            publishedVersion = publishResult.Version;

            record = new GatewayPublishRecord
            {
                Id = Guid.CreateVersion7(),
                Status = GatewayPublishStatuses.Published,
                Source = GatewayPublishSources.Publish,
                Version = publishResult.Version,
                PreviousVersion = pointerBefore > 0 ? pointerBefore : null,
                SnapshotId = publishResult.SnapshotId,
                BaselineJson = baselineJson,
                DiffJson = GatewayDiffJson.SerializeEnvelope(
                    new GatewayDiffEnvelope(cs.Changes, cs.Affected)),
                ChangeCount = cs.Changes.Count,
                Note = publishResult.CreatedNew
                    ? note
                    : string.IsNullOrWhiteSpace(note)
                        ? "运行配置不变"
                        : $"{note}（运行配置不变）",
                CreatedAt = clock.UtcNow,
                CreatedBy = actor.Id,
            };

            db.GatewayPublishRecords.Add(record);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var apply = await reloader.ApplyAndWaitAsync(publishedVersion, cancellationToken);
        await ConfirmAppliedAsync(record.Id, apply, cancellationToken);

        await audit.WriteAsync(
            "gateway.config.published",
            actor.Id,
            actor.Name,
            "gateway_config",
            publishedVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(new { version = publishedVersion, record.ChangeCount, record.Note }, JsonOptions),
            actor.Ip,
            cancellationToken);

        logger.LogInformation(
            "网关配置已发布：版本 {Version}，变更 {Count} 项，应用状态 {Status}。",
            publishedVersion,
            record.ChangeCount,
            apply.Status);

        return new GatewayPublishOutcome(
            BuildSummary(record, actor.Name, IsCurrent: true, apply.Status),
            apply);
    }

    public async Task<GatewayPublishOutcome> RollbackAsync(
        Guid recordId,
        string? note,
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        GatewayPublishRecord record;
        long fromVersion;
        long toVersion;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0})",
                new object[] { Mc609AdvisoryLocks.Configuration },
                cancellationToken);

            var target = await db.GatewayPublishRecords
                .FirstOrDefaultAsync(x => x.Id == recordId, cancellationToken)
                ?? throw BusinessErrorException.NotFound("发布记录");

            if (target.Status is not (GatewayPublishStatuses.Published or GatewayPublishStatuses.Adopted)
                || target.Version is null
                || target.SnapshotId is null)
            {
                throw BusinessErrorException.Invalid(
                    "rollback_target_invalid",
                    "该记录没有对应的生效版本，不能作为回滚目标。");
            }

            fromVersion = await pointerStore.ReadVersionAsync(cancellationToken);
            if (fromVersion == target.Version.Value)
            {
                throw BusinessErrorException.Invalid(
                    "publish_no_changes",
                    "该版本已经是当前生效版本。");
            }

            toVersion = target.Version.Value;
            await publisher.RollbackPointerAsync(target.SnapshotId.Value, toVersion, actor.Id, cancellationToken);

            record = new GatewayPublishRecord
            {
                Id = Guid.CreateVersion7(),
                Status = GatewayPublishStatuses.Published,
                Source = GatewayPublishSources.Rollback,
                Version = toVersion,
                PreviousVersion = fromVersion > 0 ? fromVersion : null,
                SnapshotId = target.SnapshotId,
                BaselineJson = target.BaselineJson,
                DiffJson = GatewayDiffJson.SerializeRollback(fromVersion, toVersion),
                ChangeCount = 0,
                Note = string.IsNullOrWhiteSpace(note)
                    ? $"回滚到版本 {toVersion}"
                    : $"{note}（回滚到版本 {toVersion}）",
                CreatedAt = clock.UtcNow,
                CreatedBy = actor.Id,
            };

            db.GatewayPublishRecords.Add(record);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var apply = await reloader.ApplyAndWaitAsync(toVersion, cancellationToken);
        await ConfirmAppliedAsync(record.Id, apply, cancellationToken);

        await audit.WriteAsync(
            "gateway.config.rolled_back",
            actor.Id,
            actor.Name,
            "gateway_config",
            toVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonSerializer.Serialize(new { from = fromVersion, to = toVersion }, JsonOptions),
            actor.Ip,
            cancellationToken);

        logger.LogInformation(
            "网关配置已回滚：版本 {From} → {To}，应用状态 {Status}。",
            fromVersion,
            toVersion,
            apply.Status);

        return new GatewayPublishOutcome(
            BuildSummary(record, actor.Name, IsCurrent: true, apply.Status),
            apply);
    }

    public async Task<IReadOnlyList<GatewayPublishRecordListItem>> ListAsync(CancellationToken cancellationToken)
    {
        var records = await db.GatewayPublishRecords
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);

        var pointerVersion = await pointerStore.ReadVersionAsync(cancellationToken);
        var runtime = runtimeStatus.Snapshot();
        var names = await ResolveUserNamesAsync(
            records.Select(x => x.CreatedBy), cancellationToken);

        return records
            .Select(record =>
            {
                var summary = BuildSummary(
                    record,
                    names.GetValueOrDefault(record.CreatedBy ?? Guid.Empty),
                    IsCurrent: record.Version is > 0 && record.Version == pointerVersion,
                    DerivedStatusOf(record, pointerVersion, runtime));
                return new GatewayPublishRecordListItem(summary, summary.IsCurrent, summary.DerivedStatus);
            })
            .ToList();
    }

    public async Task<GatewayPublishDetailResult> GetDetailAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var record = await db.GatewayPublishRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
            ?? throw BusinessErrorException.NotFound("发布记录");

        var pointerVersion = await pointerStore.ReadVersionAsync(cancellationToken);
        var names = await ResolveUserNamesAsync([record.CreatedBy], cancellationToken);

        return new GatewayPublishDetailResult(
            record,
            record.Version is > 0 && record.Version == pointerVersion,
            DerivedStatusOf(record, pointerVersion, runtimeStatus.Snapshot()),
            names.GetValueOrDefault(record.CreatedBy ?? Guid.Empty));
    }

    /// <summary>宿主启动时补种阶段 4 基线；幂等，可安全重复调用。</summary>
    public async Task SeedBaselineIfMissingAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            new object[] { Mc609AdvisoryLocks.Configuration },
            cancellationToken);

        var applications = await db.GatewayApplications.AsNoTracking().ToListAsync(cancellationToken);
        var routes = await db.GatewayRoutes.AsNoTracking().ToListAsync(cancellationToken);
        var clusters = await db.GatewayClusters.AsNoTracking().ToListAsync(cancellationToken);
        var destinations = await db.GatewayDestinations.AsNoTracking().ToListAsync(cancellationToken);

        await EnsureBaselineCoreAsync(applications, routes, clusters, destinations, null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task EnsureBaselineCoreAsync(
        IReadOnlyList<GatewayApplication> applications,
        IReadOnlyList<GatewayRoute> routes,
        IReadOnlyList<GatewayCluster> clusters,
        IReadOnlyList<GatewayDestination> destinations,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        var hasRecord = await db.GatewayPublishRecords.AnyAsync(cancellationToken);
        if (hasRecord)
        {
            return;
        }

        var pointer = await db.GatewayPublishedPointers
            .FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);
        if (pointer is null)
        {
            return;
        }

        db.GatewayPublishRecords.Add(new GatewayPublishRecord
        {
            Id = Guid.CreateVersion7(),
            Status = GatewayPublishStatuses.Adopted,
            Source = GatewayPublishSources.Adopt,
            Version = pointer.Version,
            SnapshotId = pointer.SnapshotId,
            BaselineJson = GatewayBaselineJson.Serialize(
                GatewayBaselineDocument.FromEntities(applications, routes, clusters, destinations)),
            DiffJson = GatewayDiffJson.SerializeEnvelope(new GatewayDiffEnvelope([], [])),
            ChangeCount = 0,
            Note = "阶段 4 配置基线（自动种子）",
            CreatedAt = clock.UtcNow,
            CreatedBy = actorId,
        });

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("已种子阶段 4 配置基线：版本 {Version}。", pointer.Version);
    }

    private async Task WriteBlockedRecordAsync(
        GatewayChangesetResult cs,
        string baselineJson,
        GatewayActor actor,
        string note,
        CancellationToken cancellationToken,
        Exception? compileError = null)
    {
        List<GatewayValidationIssue> issues = compileError is null
            ? [.. cs.Validation.Blocking]
            : [.. cs.Validation.Blocking,
                new GatewayValidationIssue("compile", null, null, $"草稿编译失败：{TrimMessage(compileError)}", "修复草稿后再发布。")];

        db.GatewayPublishRecords.Add(new GatewayPublishRecord
        {
            Id = Guid.CreateVersion7(),
            Status = GatewayPublishStatuses.Blocked,
            Source = GatewayPublishSources.Publish,
            BaselineJson = baselineJson,
            DiffJson = GatewayDiffJson.SerializeEnvelope(
                new GatewayDiffEnvelope(cs.Changes, cs.Affected)),
            ValidationJson = JsonSerializer.Serialize(issues, JsonOptions),
            ChangeCount = cs.Changes.Count,
            Note = note,
            CreatedAt = clock.UtcNow,
            CreatedBy = actor.Id,
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task ConfirmAppliedAsync(Guid recordId, GatewayApplyOutcome apply, CancellationToken cancellationToken)
    {
        if (apply.Status != GatewayApplyOutcome.Applied)
        {
            return;
        }

        var tracked = await db.GatewayPublishRecords
            .FirstOrDefaultAsync(x => x.Id == recordId, cancellationToken);
        if (tracked is not null && tracked.AppliedAt is null)
        {
            tracked.AppliedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<Dictionary<Guid, string>> ResolveUserNamesAsync(
        IEnumerable<Guid?> userIds,
        CancellationToken cancellationToken)
    {
        var ids = userIds.Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        return await db.Users
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new { x.Id, x.DisplayName })
            .ToDictionaryAsync(x => x.Id, x => x.DisplayName, cancellationToken);
    }

    private static string? DerivedStatusOf(
        GatewayPublishRecord record,
        long pointerVersion,
        GatewayApplyOutcome runtime)
        => record.Status == GatewayPublishStatuses.Blocked || record.Version is null
            ? null
            : pointerVersion <= 0 || record.Version != pointerVersion
                ? "superseded"
                : runtime.Status;

    private static GatewayPublishRecordSummary BuildSummary(
        GatewayPublishRecord record,
        string? createdByName,
        bool IsCurrent,
        string? derivedStatus)
        => new(
            record.Id,
            record.Status,
            record.Source,
            record.Version,
            record.PreviousVersion,
            record.ChangeCount,
            record.Note,
            record.CreatedAt,
            createdByName,
            record.AppliedAt,
            IsCurrent,
            derivedStatus);

    private static string SummarizeIssues(IReadOnlyList<GatewayValidationIssue> issues)
        => issues.Count <= 5
            ? string.Join("；", issues.Select(x => x.Message))
            : string.Join("；", issues.Take(5).Select(x => x.Message)) + $" 等 {issues.Count} 项问题。";

    private static string TrimMessage(Exception ex)
        => ex.Message.Length > 200 ? ex.Message[..200] + "…" : ex.Message;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
    };
}
