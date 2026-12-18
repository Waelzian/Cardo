using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerTaskService
{
    private async Task EnsureTaskReplayMatchesAsync(
        ServerTask existing,
        Actor actor,
        string action,
        string target,
        string? reason,
        NormalizedSelector selector,
        string? parametersJson,
        CancellationToken cancellationToken)
    {
        if (existing.RequestedByUserId != actor.Id)
        {
            throw BusinessErrorException.Conflict(
                "idempotency_conflict",
                "同一 Idempotency-Key 已用于其他请求。");
        }

        if (!string.Equals(existing.Action, action, StringComparison.Ordinal)
            || !string.Equals(existing.Target, target, StringComparison.Ordinal)
            || !string.Equals(existing.Reason ?? string.Empty, reason ?? string.Empty, StringComparison.Ordinal)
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
    }

    public async Task<ServerTaskResponse> CancelAsync(
        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var task = await db.ServerTasks.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("批量任务");
        var taskCommands = await db.ServerCommands
            .Where(x => x.TaskId == id)
            .ToListAsync(cancellationToken);
        var active = taskCommands
            .Where(x => x.Status is ServerCommandStatuses.PendingApproval
                or ServerCommandStatuses.Queued
                or ServerCommandStatuses.Running)
            .ToList();

        if (active.Count == 0)
        {
            throw BusinessErrorException.Conflict("invalid_transition", "任务没有可取消的命令。");
        }

        var now = clock.UtcNow;
        var runningIds = new List<(Guid ServerId, Guid CommandId)>();

        foreach (var command in active)
        {
            if (command.Status == ServerCommandStatuses.Running)
            {
                runningIds.Add((command.ServerId, command.Id));
            }

            ServerCommandService.MarkCancelled(command, "用户取消了批量任务。", now);
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            foreach (var command in active)
            {
                await audit.WriteAsync(
                    "server.command.cancelled",
                    actor.Id,
                    actor.Name,
                    "server",
                    command.ServerId.ToString(),
                    JsonSerializer.Serialize(new
                    {
                        command.Id,
                        command.Action,
                        command.Target,
                        taskId = id,
                        command.Status,
                    }),
                    actor.IpAddress,
                    cancellationToken);
            }

            await audit.WriteAsync(
                "server.task.cancelled",
                actor.Id,
                actor.Name,
                "server_task",
                task.Id.ToString(),
                JsonSerializer.Serialize(new { commands = active.Count }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var (serverId, commandId) in runningIds)
        {
            await commands.NotifyAgentCancelAsync(serverId, commandId, "cancelled", CancellationToken.None);
        }

        return await GetAsync(id, cancellationToken);
    }
}
