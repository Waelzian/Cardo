using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerTaskService
{
    public async Task<ServerTaskResponse> ApproveAsync(        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var task = await GetTaskAsync(id, cancellationToken);
        await EnsureCanApproveAsync(task, actor, cancellationToken);
        var pending = await PendingCommandsAsync(id, cancellationToken);
        var approved = new List<ServerCommand>(pending.Count);
        var failedCommands = new List<ServerCommand>();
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
                    // 审批瞬间目标已停用/只读/删除或审批过期：只失败这一条，不让整批任务回滚。
                    var failedCommand = await MarkUnavailableAsync(
                        pendingCommand.Id,
                        pendingCommand.ServerId,
                        ex.Message,
                        cancellationToken);
                    if (failedCommand is not null)
                    {
                        failedCommands.Add(failedCommand);
                        failed++;
                    }
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            foreach (var command in failedCommands)
            {
                await commands.WriteCompletedFailureAuditAsync(
                    command,
                    command.Reason ?? "目标节点不可用，命令审批失败。",
                    "task_approval",
                    cancellationToken);
            }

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

        await dispatcher.DispatchTaskQueuedAsync(task.Id, cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<ServerTaskResponse> RejectAsync(
        Guid id,
        string? reason,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var task = await GetTaskAsync(id, cancellationToken);
        await EnsureCanApproveAsync(task, actor, cancellationToken);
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
        => exception.Code is "server_disabled"
            or "server_read_only"
            or "not_found"
            or "approval_expired"
            or "capability_unavailable"
            or "not_supported";

    /// <summary>把因目标状态变化或审批过期无法审批的子命令收敛为 failed，并保留申请原因。</summary>
    private async Task<ServerCommand?> MarkUnavailableAsync(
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
            return null;
        }

        var now = clock.UtcNow;
        command.Status = ServerCommandStatuses.Failed;
        command.Reason = ServerCommandSupport.WithDecisionNote(command.Reason, reason);
        command.CompletedAt = now;
        command.UpdatedAt = now;
        return command;
    }

    private async Task EnsureCanApproveAsync(
        ServerTask task,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (actor.Id is null)
        {
            throw BusinessErrorException.Forbidden(
                "forbidden",
                "申请人不能审批自己的批量任务。",
                new Dictionary<string, object?> { ["reason"] = "self_approval" });
        }

        if (actor.Id == task.RequestedByUserId
            && await approvalPeers.HasOtherApproverAsync(actor.Id.Value, cancellationToken))
        {
            await audit.WriteAsync(
                "server.task.approval_denied",
                actor.Id,
                actor.Name,
                "server_task",
                task.Id.ToString(),
                JsonSerializer.Serialize(new { task.Id, reason = "self_approval" }),
                actor.IpAddress,
                cancellationToken,
                result: "failure");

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
