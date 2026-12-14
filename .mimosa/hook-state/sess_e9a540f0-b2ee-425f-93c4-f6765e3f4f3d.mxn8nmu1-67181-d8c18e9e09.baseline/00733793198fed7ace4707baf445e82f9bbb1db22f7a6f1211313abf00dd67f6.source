using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 批量命令任务：目标展开、子命令创建、幂等、聚合状态与批量审批。
/// 并发上限由 <see cref="ServerCommandDispatcher"/> 按任务控制。
/// </summary>
public sealed class ServerTaskService(
    CardoDbContext db,
    ServerCommandService commands,
    ServerCommandDispatcher dispatcher,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<ServerTaskListResponse> ListAsync(
        int? limit,
        string? cursor,
        CancellationToken cancellationToken)
    {
        var take = ServerPaging.Normalize(limit);
        var position = ServerCursor.ParseOrThrow(cursor);

        IQueryable<ServerTask> query = position is { } p
            ? db.ServerTasks
                .FromSqlInterpolated($"""
                    SELECT * FROM server.server_tasks
                    WHERE (created_at, id) < ({p.Timestamp}, {p.Id})
                    """)
                .AsNoTracking()
            : db.ServerTasks.AsNoTracking();

        var tasks = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(take + 1)
            .ToListAsync(cancellationToken);

        var summaries = await SummariesAsync(tasks, take, cancellationToken);
        var nextCursor = ServerPaging.NextCursor(tasks, take, x => x.CreatedAt, x => x.Id);

        return new ServerTaskListResponse(summaries, nextCursor);
    }

    public async Task<ServerTaskResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var task = await db.ServerTasks
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("批量任务");

        var commandRows = await db.ServerCommands
            .AsNoTracking()
            .Where(x => x.TaskId == id)
            .OrderBy(x => x.RequestedAt)
            .ToListAsync(cancellationToken);

        var serverIds = commandRows.Select(x => x.ServerId).Distinct().ToList();
        var serverNames = await db.Servers
            .AsNoTracking()
            .Where(x => serverIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var items = commandRows
            .Select(command => new ServerTaskItemResponse(
                command.ServerId,
                serverNames.GetValueOrDefault(command.ServerId, "—"),
                command.Id,
                command.Status,
                command.StartedAt,
                command.CompletedAt,
                command.ExitCode,
                command.Reason))
            .OrderBy(x => x.ServerName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ServerTaskResponse(ServerTaskProjection.ToSummary(task, commandRows), items);
    }

    public async Task<ServerTaskResponse> CreateAsync(
        CreateServerTaskRequest request,
        string? idempotencyKey,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var key = ServerTaskTargeting.NormalizeIdempotencyKey(idempotencyKey);
        var action = ServerCommandSupport.ValidateAction(request.Action);
        var target = ServerTaskTargeting.NormalizeTarget(action, request.Target);
        var reason = ServerCommandSupport.Trim(request.Reason, 500);
        var selector = ServerTaskTargeting.Normalize(request.Selector);
        var parametersJson = ServerCommandSupport.NormalizeParameters(action, request.ParametersJson);

        var existing = await db.ServerTasks
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);

        if (existing is not null)
        {
            // 幂等键由客户端生成，但不允许命中其他用户的任务。
            if (existing.RequestedByUserId != actor.Id)
            {
                throw BusinessErrorException.Conflict(
                    "idempotency_conflict",
                    "同一 Idempotency-Key 已用于其他请求。");
            }

            if (!string.Equals(existing.Action, action, StringComparison.Ordinal)
                || !string.Equals(existing.Target, target, StringComparison.Ordinal)
                || !string.Equals(existing.TargetMode, selector.Mode, StringComparison.Ordinal)
                || !string.Equals(existing.TargetDetail, selector.Detail, StringComparison.Ordinal))
            {
                throw BusinessErrorException.Conflict(
                    "idempotency_conflict",
                    "同一 Idempotency-Key 已用于不同的批量请求。");
            }

            var storedParameters = await db.ServerCommands
                .AsNoTracking()
                .Where(x => x.TaskId == existing.Id)
                .Select(x => x.ParametersJson)
                .FirstOrDefaultAsync(cancellationToken);

            if (!string.Equals(
                    storedParameters ?? string.Empty,
                    parametersJson ?? string.Empty,
                    StringComparison.Ordinal))
            {
                throw BusinessErrorException.Conflict(
                    "idempotency_conflict",
                    "同一 Idempotency-Key 已用于不同的批量请求。");
            }

            return await GetAsync(existing.Id, cancellationToken);
        }

        var servers = await ServerTaskTargeting.ExpandAsync(db, selector, cancellationToken);
        if (servers.Count == 0)
        {
            throw BusinessErrorException.Invalid("no_targets", "目标筛选没有匹配到任何服务器。");
        }

        var now = clock.UtcNow;
        var task = new ServerTask
        {
            Id = Guid.CreateVersion7(),
            Action = action,
            Target = target,
            TargetMode = selector.Mode,
            TargetDetail = selector.Detail,
            Reason = reason,
            RequestedByUserId = actor.Id,
            RequestedByName = ServerCommandSupport.Trim(actor.Name, 128),
            IdempotencyKey = key,
            CreatedAt = now,
            UpdatedAt = now,
        };

        foreach (var server in servers)
        {
            var built = ServerTaskTargeting.BuildCommand(
                task.Id,
                server,
                action,
                target,
                reason,
                actor,
                now);
            built.ParametersJson = parametersJson;
            task.Commands.Add(built);
        }

        db.ServerTasks.Add(task);

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.task.created",
                actor.Id,
                actor.Name,
                "server_task",
                task.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    task.Action,
                    task.Target,
                    task.TargetMode,
                    servers = servers.Count,
                }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            db.ChangeTracker.Clear();
            var stored = await db.ServerTasks
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);

            if (stored is null)
            {
                throw;
            }

            if (stored.RequestedByUserId != actor.Id)
            {
                throw BusinessErrorException.Conflict(
                    "idempotency_conflict",
                    "同一 Idempotency-Key 已用于其他请求。");
            }

            return await GetAsync(stored.Id, cancellationToken);
        }

        // 任务内同时最多 5 条执行中，一次请求只需推进首批；其余由后台泵与终态补发推进。
        foreach (var command in task.Commands
                     .Where(x => x.Status == ServerCommandStatuses.Queued)
                     .Take(ServerTaskLimits.MaxConcurrentCommands))
        {
            await dispatcher.DispatchAsync(command, cancellationToken);
        }

        return await GetAsync(task.Id, cancellationToken);
    }

    public async Task<ServerTaskResponse> ApproveAsync(        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var task = await GetTaskAsync(id, cancellationToken);
        EnsureCanApprove(task, actor);
        var pending = await PendingCommandsAsync(id, cancellationToken);
        var approved = new List<ServerCommand>(pending.Count);
        var failed = 0;

        // 整个任务的审批与审计放在一个事务里，避免中途失败留下部分已审批。
        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            foreach (var pendingCommand in pending)
            {
                try
                {
                    approved.Add(await commands.PrepareApproveAsync(
                        pendingCommand.ServerId,
                        pendingCommand.Id,
                        actor,
                        cancellationToken));
                }
                catch (BusinessErrorException ex) when (IsTargetUnavailable(ex))
                {
                    // 审批瞬间目标已停用/只读/删除：只失败这一条，不让整批任务回滚。
                    failed += await MarkUnavailableAsync(
                        pendingCommand.Id,
                        pendingCommand.ServerId,
                        ex.Message,
                        cancellationToken);
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            foreach (var command in approved)
            {
                await commands.WriteApproveAuditAsync(command, actor, cancellationToken);
            }

            await audit.WriteAsync(
                "server.task.approved",
                actor.Id,
                actor.Name,
                "server_task",
                task.Id.ToString(),
                JsonSerializer.Serialize(new { commands = approved.Count, failed }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var command in approved.Take(ServerTaskLimits.MaxConcurrentCommands))
        {
            await dispatcher.DispatchAsync(command, cancellationToken);
        }

        return await GetAsync(id, cancellationToken);
    }

    public async Task<ServerTaskResponse> RejectAsync(
        Guid id,
        string? reason,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var task = await GetTaskAsync(id, cancellationToken);
        EnsureCanApprove(task, actor);
        var pending = await PendingCommandsAsync(id, cancellationToken);
        var decisionReason = ServerCommandSupport.Trim(reason, 500) ?? "批量任务审批被拒绝。";
        var rejected = new List<ServerCommand>(pending.Count);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            foreach (var pendingCommand in pending)
            {
                rejected.Add(await commands.PrepareRejectAsync(
                    pendingCommand.ServerId,
                    pendingCommand.Id,
                    decisionReason,
                    actor,
                    cancellationToken));
            }

            await db.SaveChangesAsync(cancellationToken);

            foreach (var command in rejected)
            {
                await commands.WriteRejectAuditAsync(command, actor, cancellationToken);
            }

            await audit.WriteAsync(
                "server.task.rejected",
                actor.Id,
                actor.Name,
                "server_task",
                task.Id.ToString(),
                JsonSerializer.Serialize(new { commands = rejected.Count, reason = decisionReason }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        return await GetAsync(id, cancellationToken);
    }

    private static bool IsTargetUnavailable(BusinessErrorException exception)
        => exception.Code is "server_disabled" or "server_read_only" or "not_found";

    /// <summary>把因目标状态变化无法审批的子命令收敛为 failed，并保留申请原因。</summary>
    private async Task<int> MarkUnavailableAsync(
        Guid commandId,
        Guid serverId,
        string reason,
        CancellationToken cancellationToken)
    {
        var command = await db.ServerCommands.FirstOrDefaultAsync(
            x => x.Id == commandId && x.ServerId == serverId,
            cancellationToken);

        if (command is null)
        {
            return 0;
        }

        var now = clock.UtcNow;
        command.Status = ServerCommandStatuses.Failed;
        command.Reason = ServerCommandSupport.WithDecisionNote(command.Reason, reason);
        command.CompletedAt = now;
        command.UpdatedAt = now;
        return 1;
    }

    private static void EnsureCanApprove(ServerTask task, Actor actor)
    {
        if (actor.Id is null || actor.Id == task.RequestedByUserId)
        {
            throw BusinessErrorException.Forbidden(
                "forbidden",
                "申请人不能审批自己的批量任务。",
                new Dictionary<string, object?> { ["reason"] = "self_approval" });
        }
    }

    private async Task<List<(Guid Id, Guid ServerId)>> PendingCommandsAsync(
        Guid taskId,
        CancellationToken cancellationToken)
    {
        var pending = await db.ServerCommands
            .Where(x => x.TaskId == taskId && x.Status == ServerCommandStatuses.PendingApproval)
            .Select(x => new { x.Id, x.ServerId })
            .ToListAsync(cancellationToken);

        if (pending.Count == 0)
        {
            throw BusinessErrorException.Conflict("invalid_transition", "任务没有待审批的命令。");
        }

        return pending.Select(x => (x.Id, x.ServerId)).ToList();
    }

    private async Task<List<ServerTaskSummaryResponse>> SummariesAsync(
        List<ServerTask> tasks,
        int take,
        CancellationToken cancellationToken)
    {
        var selected = tasks.Take(take).ToList();
        var ids = selected.Select(x => x.Id).ToList();

        var commandRows = await db.ServerCommands
            .AsNoTracking()
            .Where(x => x.TaskId != null && ids.Contains(x.TaskId.Value))
            .Select(x => new { x.TaskId, x.Status })
            .ToListAsync(cancellationToken);

        var byTask = commandRows
            .GroupBy(x => x.TaskId!.Value)
            .ToDictionary(x => x.Key, x => x.Select(row => row.Status).ToList());

        return selected
            .Select(task => ServerTaskProjection.ToSummary(
                task,
                byTask.GetValueOrDefault(task.Id) ?? []))
            .ToList();
    }

    private async Task<ServerTask> GetTaskAsync(Guid id, CancellationToken cancellationToken)
        => await db.ServerTasks.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("批量任务");
}
