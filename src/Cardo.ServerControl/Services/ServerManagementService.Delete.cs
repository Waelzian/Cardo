using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerManagementService
{
    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        using var updateGate = await AcquireUpdateGateAsync(id, cancellationToken);

        var server = await GetEntityAsync(id, cancellationToken);

        foreach (var guard in deletionGuards)
        {
            await guard.EnsureCanDeleteAsync(id, cancellationToken);
        }

        var now = clock.UtcNow;
        var cancelledCommands = new List<ServerCommand>();

        server.DeletedAt = now;
        server.UpdatedAt = now;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            cancelledCommands = await commands.FailBlockedByServerStateAsync(
                id,
                disabled: true,
                readOnly: false,
                actor,
                cancellationToken);

            await audit.WriteAsync(
                "server.deleted",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new { server.Name }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var command in cancelledCommands)
        {
            try
            {
                await commands.NotifyAgentCancelAsync(
                    id,
                    command.Id,
                    "server_deleted",
                    CancellationToken.None);
            }
            catch (Exception)
            {
                // 删除流程最终会终止代理连接。
            }
        }

        await CloseOpenTerminalsAsync(id, "server_deleted", CancellationToken.None);
        await certificates.RevokeAsync(id, cancellationToken);
        await hub.TerminateAsync(id, "server_deleted", cancellationToken);
        await runtime.MarkOfflineAsync(id, "server deleted", cancellationToken);
    }

    private async Task CloseOpenTerminalsAsync(
        Guid serverId,
        string reason,
        CancellationToken cancellationToken)
    {
        var sessions = await db.ServerTerminalSessions
            .Where(x => x.ServerId == serverId && x.Status == ServerTerminalStatuses.Open)
            .ToListAsync(cancellationToken);

        if (sessions.Count == 0)
        {
            return;
        }

        var now = clock.UtcNow;

        foreach (var session in sessions)
        {
            session.Status = ServerTerminalStatuses.Closed;
            session.EndedAt = now;
            session.CloseReason = reason;
            session.LastError ??= "服务器状态或能力变更，终端会话已关闭。";
        }

        // 先落库再通知代理，避免桥接收尾先写回把状态变更原因覆盖成 agent_closed。
        await db.SaveChangesAsync(cancellationToken);

        foreach (var session in sessions)
        {
            hub.TrySend(serverId, new ServerMessage
            {
                TerminalClose = new TerminalClose
                {
                    SessionId = session.Id.ToString("N"),
                    Reason = reason,
                },
            });
        }
    }
}
