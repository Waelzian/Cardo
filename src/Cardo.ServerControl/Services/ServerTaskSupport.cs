using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

internal static class ServerTaskSupport
{
    /// <summary>
    /// 任务级审批策略：只要任务内任一节点需要审批，整批未执行命令都进入待审批，
    /// 避免同一批次部分节点先执行、部分节点等待审批。
    /// </summary>
    public static void ApplyUniformApproval(ServerTask task)
    {
        if (!task.Commands.Any(x => x.Status == ServerCommandStatuses.PendingApproval))
        {
            return;
        }

        foreach (var command in task.Commands.Where(x => x.Status == ServerCommandStatuses.Queued))
        {
            command.Status = ServerCommandStatuses.PendingApproval;
            command.ApprovalRequired = true;
        }
    }

    public static async Task WriteFailedCommandAuditsAsync(
        CardoDbContext db,
        ServerTask task,
        AuditEventWriter audit,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var command in task.Commands.Where(x => x.Status == ServerCommandStatuses.Failed))
        {
            var reason = command.Reason ?? "目标节点不可用，批量命令未下发。";
            await audit.WriteAsync(
                "server.command.completed",
                command.RequestedByUserId,
                command.RequestedByName,
                "server",
                command.ServerId.ToString(),
                JsonSerializer.Serialize(new
                {
                    command.Id,
                    command.Action,
                    command.Target,
                    command.Status,
                    reason,
                    source = "task_creation",
                }),
                actor.IpAddress,
                cancellationToken,
                result: "failure");
        }
    }
}
