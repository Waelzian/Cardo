using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>把排队命令下发给在线代理，并在下发前复核只读/停用状态。</summary>
public sealed class ServerCommandDispatcher(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task DispatchQueuedAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var commands = await db.ServerCommands
            .Where(x => x.ServerId == serverId && x.Status == ServerCommandStatuses.Queued)
            .OrderBy(x => x.RequestedAt)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var command in commands)
        {
            await DispatchAsync(command, cancellationToken);
        }
    }

    public async Task DispatchAsync(ServerCommand command, CancellationToken cancellationToken)
    {
        var server = await db.Servers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == command.ServerId && x.DeletedAt == null, cancellationToken);

        if (server is null)
        {
            await FailAsync(command, "服务器已删除，命令取消。", cancellationToken);
            return;
        }

        if (!ServerActions.IsReadOnlyAllowed(command.Action)
            && (server.ReadOnly || server.Status != ServerStatuses.Active))
        {
            await FailAsync(command, "服务器已切换为只读或停用，命令取消。", cancellationToken);
            return;
        }

        if (!hub.IsOnline(command.ServerId))
        {
            command.Status = ServerCommandStatuses.Queued;
            command.Reason = "代理离线，命令已排队等待重连。";
            command.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var key = command.Id.ToString("N");
        var message = new ServerMessage
        {
            ExecuteCommand = new ExecuteCommand
            {
                CommandId = key,
                Action = command.Action,
                Target = command.Target,
                ApprovalId = key,
                AuditId = key,
            },
        };

        command.Status = ServerCommandStatuses.Running;
        command.StartedAt = clock.UtcNow;
        command.UpdatedAt = clock.UtcNow;
        command.Reason = null;
        await db.SaveChangesAsync(cancellationToken);

        hub.Send(command.ServerId, message);
    }

    private async Task FailAsync(ServerCommand command, string reason, CancellationToken cancellationToken)
    {
        command.Status = ServerCommandStatuses.Failed;
        command.Reason = reason;
        command.CompletedAt = clock.UtcNow;
        command.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.command.completed",
            command.RequestedByUserId,
            command.RequestedByName,
            "server",
            command.ServerId.ToString(),
            JsonSerializer.Serialize(new { command.Id, command.Action, command.Status, reason }),
            null,
            cancellationToken);
    }
}
