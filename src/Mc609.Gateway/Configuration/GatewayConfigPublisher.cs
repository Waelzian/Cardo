using System.Reflection;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy.Configuration;

namespace Mc609.Gateway.Configuration;

public sealed record GatewayPublishResult(Guid SnapshotId, long Version, bool CreatedNew);

public static class GatewayYarpVersion
{
    /// <summary>快照记录编译使用的 YARP 版本；升级后即使载荷相同也重新编译一版。</summary>
    public static string Value { get; } =
        typeof(RouteConfig).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion?
            .Split('+')[0]
        ?? "2.3.0";
}

/// <summary>
/// 在管理事务内写不可变快照并切换 pointer，或对既有快照做回退切换。
/// 调用方必须已开启事务并取得 advisory lock。
/// </summary>
public sealed class GatewayConfigPublisher(
    Mc609DbContext db,
    IClock clock,
    IOptions<GatewayRuntimeOptions> options,
    ILogger<GatewayConfigPublisher> logger)
{
    public async Task<GatewayPublishResult> PublishAsync(
        GatewayCompileResult compiled,
        Guid? actorId,
        string source,
        string? note,
        CancellationToken cancellationToken)
    {
        var pointer = await db.GatewayPublishedPointers
            .FirstOrDefaultAsync(x => x.Id == 1, cancellationToken);

        if (pointer is not null)
        {
            var current = await db.GatewayConfigSnapshots
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == pointer.SnapshotId, cancellationToken);

            if (current is not null
                && current.Hash == compiled.Hash
                && current.SchemaVersion == GatewaySnapshotDocument.CurrentSchemaVersion
                && current.YarpVersion == GatewayYarpVersion.Value)
            {
                logger.LogDebug("配置载荷未变化，跳过写快照，沿用版本 {Version}。", current.Version);
                return new GatewayPublishResult(current.Id, current.Version, false);
            }
        }

        var now = clock.UtcNow;
        var snapshot = new GatewayConfigSnapshot
        {
            Id = Guid.CreateVersion7(),
            SchemaVersion = GatewaySnapshotDocument.CurrentSchemaVersion,
            YarpVersion = GatewayYarpVersion.Value,
            Payload = GatewaySnapshotJson.Serialize(compiled.Document),
            Hash = compiled.Hash,
            Source = source,
            Note = note,
            CreatedAt = now,
            CreatedBy = actorId,
        };

        db.GatewayConfigSnapshots.Add(snapshot);
        await db.SaveChangesAsync(cancellationToken);

        await SwitchPointerAsync(pointer, snapshot.Id, snapshot.Version, actorId, cancellationToken);

        await CleanupAsync(snapshot.Id, cancellationToken);

        logger.LogInformation(
            "已写入网关配置快照版本 {Version}（{Source}），hash={Hash}。",
            snapshot.Version,
            source,
            compiled.Hash[..12]);

        return new GatewayPublishResult(snapshot.Id, snapshot.Version, true);
    }

    /// <summary>
    /// 回滚：把 pointer 条件切换到既有快照。要求调用方已校验目标快照存在，
    /// 并以当前 pointer 版本作为乐观并发条件。
    /// </summary>
    public async Task RollbackPointerAsync(
        Guid snapshotId,
        long targetVersion,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        var pointer = await db.GatewayPublishedPointers
            .FirstOrDefaultAsync(x => x.Id == 1, cancellationToken)
            ?? throw BusinessErrorException.Conflict(
                "concurrency_conflict",
                "配置指针不存在，无法回滚。");

        await SwitchPointerAsync(pointer, snapshotId, targetVersion, actorId, cancellationToken);
        logger.LogInformation("网关配置指针已回退到版本 {Version}（快照 {SnapshotId}）。", targetVersion, snapshotId);
    }

    private async Task SwitchPointerAsync(
        GatewayPublishedPointer? pointer,
        Guid snapshotId,
        long targetVersion,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        if (pointer is null)
        {
            db.GatewayPublishedPointers.Add(new GatewayPublishedPointer
            {
                Id = 1,
                SnapshotId = snapshotId,
                Version = targetVersion,
                UpdatedAt = now,
                UpdatedBy = actorId,
            });

            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var expected = pointer.Version;
        var affected = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
             UPDATE gateway.published_pointer
             SET snapshot_id = {snapshotId},
                 version = {targetVersion},
                 updated_at = {now},
                 updated_by = {actorId}
             WHERE id = 1 AND version = {expected}
             """,
            cancellationToken);

        if (affected == 0)
        {
            throw BusinessErrorException.Conflict(
                "concurrency_conflict",
                "配置指针已被他人切换，请刷新后重试。");
        }

        db.Entry(pointer).State = EntityState.Detached;
    }

    private async Task CleanupAsync(Guid currentSnapshotId, CancellationToken cancellationToken)
    {
        var retention = Math.Max(1, options.Value.SnapshotRetention);

        var keep = await db.GatewayConfigSnapshots
            .Where(x => x.Source == "auto")
            .OrderByDescending(x => x.Version)
            .Take(retention)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        if (keep.Count == 0)
        {
            return;
        }

        // 发布记录引用的快照是历史锚点，永不清理。
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
             DELETE FROM gateway.config_snapshots
             WHERE source = 'auto'
               AND id <> {currentSnapshotId}
               AND NOT (id = ANY({keep.ToArray()}))
               AND id <> (SELECT snapshot_id FROM gateway.published_pointer WHERE id = 1)
               AND id NOT IN (SELECT snapshot_id FROM gateway.publishes WHERE snapshot_id IS NOT NULL)
             """,
            cancellationToken);
    }
}
