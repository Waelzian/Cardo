using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

internal sealed record NormalizedSelector(
    string Mode,
    string Detail,
    IReadOnlyList<Guid>? ServerIds,
    string? Tag,
    Guid? EnvironmentId);

/// <summary>批量任务的目标解析、目标展开与子命令构造。</summary>
internal static class ServerTaskTargeting
{
    public const int MaxTargets = 500;

    public static NormalizedSelector Normalize(ServerTaskTarget? selector)
    {
        if (selector is null)
        {
            throw BusinessErrorException.Invalid("invalid_target", "必须提供服务器、标签或环境之一。");
        }

        var set = 0;
        if (selector.ServerIds is { Count: > 0 })
        {
            set++;
        }

        if (!string.IsNullOrWhiteSpace(selector.Tag))
        {
            set++;
        }

        if (selector.EnvironmentId is not null)
        {
            set++;
        }

        if (set != 1)
        {
            throw BusinessErrorException.Invalid(
                "invalid_target",
                "服务器列表、标签与环境只能选择一种目标方式。");
        }

        if (selector.ServerIds is { Count: > 0 } ids)
        {
            if (ids.Count > MaxTargets)
            {
                throw BusinessErrorException.Invalid(
                    "too_many_targets",
                    $"单次批量最多 {MaxTargets} 台服务器。");
            }

            var distinct = ids.Distinct().OrderBy(x => x).ToList();
            return new NormalizedSelector(
                "servers",
                JsonSerializer.Serialize(distinct),
                distinct,
                null,
                null);
        }

        if (!string.IsNullOrWhiteSpace(selector.Tag))
        {
            var tag = selector.Tag.Trim();
            if (tag.Length > 64)
            {
                throw BusinessErrorException.InvalidField("invalid_target", "tag", "标签长度不能超过 64。");
            }

            return new NormalizedSelector("tag", tag, null, tag, null);
        }

        return new NormalizedSelector(
            "environment",
            selector.EnvironmentId!.Value.ToString(),
            null,
            null,
            selector.EnvironmentId);
    }

    public static async Task<List<ServerNode>> ExpandAsync(
        CardoDbContext db,
        NormalizedSelector selector,
        CancellationToken cancellationToken)
    {
        IQueryable<ServerNode> query = db.Servers
            .AsNoTracking()
            .Where(x => x.DeletedAt == null);

        if (selector.ServerIds is { } ids)
        {
            var servers = await query
                .Where(x => ids.Contains(x.Id))
                .ToListAsync(cancellationToken);

            var order = ids
                .Select((value, index) => (value, index))
                .ToDictionary(x => x.value, x => x.index);

            return servers
                .OrderBy(x => order.GetValueOrDefault(x.Id, int.MaxValue))
                .Take(MaxTargets)
                .ToList();
        }

        if (selector.Tag is { } tag)
        {
            var json = JsonSerializer.Serialize(new[] { tag });

            // 用标量查询取 ID，避免 FromSql 对 Servers 的 xmin 影子属性抱怨缺列。
            var taggedIds = await db.Database
                .SqlQuery<Guid>($"""
                    SELECT id AS "Value" FROM server.servers
                    WHERE deleted_at IS NULL AND tags @> {json}::jsonb
                    ORDER BY name
                    LIMIT {MaxTargets + 1}
                    """)
                .ToListAsync(cancellationToken);

            if (taggedIds.Count > MaxTargets)
            {
                throw BusinessErrorException.Invalid(
                    "too_many_targets",
                    $"单次批量最多 {MaxTargets} 台服务器。");
            }

            if (taggedIds.Count == 0)
            {
                return [];
            }

            var tagged = await query
                .Where(x => taggedIds.Contains(x.Id))
                .ToListAsync(cancellationToken);

            var order = taggedIds
                .Select((value, index) => (value, index))
                .ToDictionary(x => x.value, x => x.index);

            return tagged
                .OrderBy(x => order.GetValueOrDefault(x.Id, int.MaxValue))
                .ToList();
        }

        var matched = await query
            .Where(x => x.EnvironmentId == selector.EnvironmentId)
            .OrderBy(x => x.Name)
            .Take(MaxTargets + 1)
            .ToListAsync(cancellationToken);

        if (matched.Count > MaxTargets)
        {
            throw BusinessErrorException.Invalid(
                "too_many_targets",
                $"单次批量最多 {MaxTargets} 台服务器。");
        }

        return matched;
    }

    public static ServerCommand BuildCommand(
        Guid taskId,
        ServerNode server,
        string action,
        string target,
        string? reason,
        Actor actor,
        DateTimeOffset now)
    {
        var command = new ServerCommand
        {
            Id = Guid.CreateVersion7(),
            TaskId = taskId,
            ServerId = server.Id,
            Action = action,
            Target = target,
            ApprovalRequired = false,
            RequestedByUserId = actor.Id,
            RequestedByName = ServerCommandSupport.Trim(actor.Name, 128),
            RequestedAt = now,
            Reason = reason,
            UpdatedAt = now,
        };

        if (server.Status != ServerStatuses.Active)
        {
            command.Status = ServerCommandStatuses.Failed;
            command.Reason = "服务器已停用，批量命令未下发。";
            command.CompletedAt = now;
            return command;
        }

        if (!ServerActions.IsReadOnlyAllowed(action) && server.ReadOnly)
        {
            command.Status = ServerCommandStatuses.Failed;
            command.Reason = "服务器处于只读模式，批量命令未下发。";
            command.CompletedAt = now;
            return command;
        }

        var approvalRequired = ServerActions.RequiresApproval(
            action,
            ServerCommandSupport.ReadList(server.ApprovalActions));

        command.ApprovalRequired = approvalRequired;
        command.Status = approvalRequired
            ? ServerCommandStatuses.PendingApproval
            : ServerCommandStatuses.Queued;

        return command;
    }

    public static string NormalizeIdempotencyKey(string? value)
    {
        var key = (value ?? string.Empty).Trim();
        if (key.Length is 0 or > 64)
        {
            throw BusinessErrorException.InvalidField(
                "validation_failed",
                "Idempotency-Key",
                "批量任务必须提供 1 到 64 个字符的 Idempotency-Key。");
        }

        return key;
    }

    public static string NormalizeTarget(string action, string? target)
    {
        var value = (target ?? string.Empty).Trim();
        return string.Equals(action, ServerActions.SyncInventory, StringComparison.Ordinal)
               && value.Length == 0
            ? "host"
            : ServerCommandSupport.RequireTarget(value);
    }
}
