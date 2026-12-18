using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>批量失败重试：只重建失败节点的子命令，任务与审计保持独立。</summary>
public sealed class ServerTaskRetryService(
    CardoDbContext db,
    ServerCommandDispatcher dispatcher,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<ServerTaskResponse> RetryFailedAsync(
        Guid id,
        string? idempotencyKey,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var key = ServerTaskTargeting.NormalizeIdempotencyKey(idempotencyKey);

        var existing = await db.ServerTasks
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);
        if (existing is not null)
        {
            return await ResolveIdempotentRetryAsync(existing, id, actor, cancellationToken);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // 锁定原任务行，避免并发重试各自看到 active=0 后重复创建重试任务。
        var task = await db.ServerTasks
                       .FromSqlInterpolated($"""
                           SELECT * FROM server.server_tasks
                           WHERE id = {id}
                           FOR UPDATE
                           """)
                       .FirstOrDefaultAsync(cancellationToken)
                   ?? throw BusinessErrorException.NotFound("批量任务");

        existing = await db.ServerTasks
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);
        if (existing is not null)
        {
            return await ResolveIdempotentRetryAsync(existing, id, actor, cancellationToken);
        }

        if (await RetryExistsForSourceAsync(id, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "already_retried",
                "该任务已创建过重试任务，请在重试任务上继续处理失败节点。");
        }

        var commands = await db.ServerCommands
            .AsNoTracking()
            .Where(x => x.TaskId == id)
            .ToListAsync(cancellationToken);

        var active = commands.Count(x => x.Status is
            ServerCommandStatuses.PendingApproval
            or ServerCommandStatuses.Queued
            or ServerCommandStatuses.Running);

        if (active > 0)
        {
            throw BusinessErrorException.Conflict("task_running", "任务尚未结束，不能重试失败节点。");
        }

        var failed = commands
            .Where(x => x.Status == ServerCommandStatuses.Failed)
            .GroupBy(x => x.ServerId)
            .Select(group => group.OrderByDescending(x => x.RequestedAt).First())
            .ToList();

        if (failed.Count == 0)
        {
            throw BusinessErrorException.Conflict("no_failed_targets", "该任务没有失败节点可重试。");
        }

        var serverIds = failed.Select(x => x.ServerId).ToList();
        var servers = await db.Servers
            .AsNoTracking()
            .Where(x => serverIds.Contains(x.Id) && x.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (servers.Count == 0)
        {
            throw BusinessErrorException.Conflict("no_failed_targets", "失败节点已被删除，无法重试。");
        }

        ServerCommandSupport.ValidateActionTarget(task.Action, task.Target);
        var parameters = failed.ToDictionary(x => x.ServerId, x => x.ParametersJson);
        var now = clock.UtcNow;

        var retry = new ServerTask
        {
            Id = Guid.CreateVersion7(),
            Action = task.Action,
            Target = task.Target,
            TargetMode = "servers",
            TargetDetail = JsonSerializer.Serialize(servers.Select(x => x.Id).OrderBy(x => x)),
            Reason = task.Reason,
            RequestedByUserId = actor.Id,
            RequestedByName = ServerCommandSupport.Trim(actor.Name, 128),
            IdempotencyKey = key,
            CreatedAt = now,
            UpdatedAt = now,
        };

        foreach (var server in servers)
        {
            var command = ServerTaskTargeting.BuildCommand(
                retry.Id,
                server,
                task.Action,
                task.Target,
                task.Reason,
                actor,
                now);
            command.ParametersJson = parameters.GetValueOrDefault(server.Id);
            retry.Commands.Add(command);
        }

        ServerTaskSupport.ApplyUniformApproval(retry);
        db.ServerTasks.Add(retry);

        try
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.task.retried",
                actor.Id,
                actor.Name,
                "server_task",
                retry.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    sourceTaskId = id,
                    retry.Id,
                    targets = servers.Count,
                    failed = retry.Commands.Count(x => x.Status == ServerCommandStatuses.Failed),
                }),
                actor.IpAddress,
                cancellationToken);

            await ServerTaskSupport.WriteFailedCommandAuditsAsync(
                db,
                retry,
                audit,
                actor,
                now,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            db.ChangeTracker.Clear();
            await transaction.RollbackAsync(cancellationToken);
            var stored = await db.ServerTasks
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);

            if (stored is null)
            {
                throw;
            }

            return await ResolveIdempotentRetryAsync(stored, id, actor, cancellationToken);
        }

        foreach (var command in retry.Commands
                     .Where(x => x.Status == ServerCommandStatuses.Queued)
                     .Take(ServerTaskLimits.MaxConcurrentCommands))
        {
            await dispatcher.DispatchAsync(command, cancellationToken);
        }

        await dispatcher.DispatchTaskQueuedAsync(retry.Id, cancellationToken);

        return await GetAsync(retry.Id, cancellationToken);
    }

    private async Task<ServerTaskResponse> ResolveIdempotentRetryAsync(
        ServerTask existing,
        Guid sourceTaskId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (existing.RequestedByUserId != actor.Id)
        {
            throw BusinessErrorException.Conflict(
                "idempotency_conflict",
                "同一 Idempotency-Key 已用于其他请求。");
        }

        var linked = await db.Database
            .SqlQuery<int>($"""
                SELECT COUNT(*)::int AS "Value"
                FROM platform.audit_events
                WHERE action = 'server.task.retried'
                  AND target_id = {existing.Id.ToString()}
                  AND detail->>'sourceTaskId' = {sourceTaskId.ToString()}
                """)
            .SingleAsync(cancellationToken);

        if (linked == 0)
        {
            throw BusinessErrorException.Conflict(
                "idempotency_conflict",
                "同一 Idempotency-Key 已用于其他批量请求。");
        }

        return await GetAsync(existing.Id, cancellationToken);
    }

    private async Task<bool> RetryExistsForSourceAsync(Guid sourceTaskId, CancellationToken cancellationToken)
    {
        var count = await db.Database
            .SqlQuery<int>($"""
                SELECT COUNT(*)::int AS "Value"
                FROM platform.audit_events
                WHERE action = 'server.task.retried'
                  AND detail->>'sourceTaskId' = {sourceTaskId.ToString()}
                """)
            .SingleAsync(cancellationToken);
        return count > 0;
    }

    private async Task<ServerTaskResponse> GetAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var task = await db.ServerTasks
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == taskId, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("批量任务");

        var commandRows = await db.ServerCommands
            .AsNoTracking()
            .Where(x => x.TaskId == taskId)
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
}
