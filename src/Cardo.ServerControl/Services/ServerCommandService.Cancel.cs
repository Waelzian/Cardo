using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using static Cardo.ServerControl.Services.ServerCommandSupport;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerCommandService
{
    private TimeSpan PendingApprovalExpiry
        => TimeSpan.FromHours(Math.Clamp(options.Value.PendingApprovalExpiryHours, 1, 24 * 30));

    private TimeSpan QueuedCommandExpiry
        => TimeSpan.FromHours(Math.Clamp(options.Value.QueuedCommandExpiryHours, 1, 24 * 30));

    private async Task WriteDeniedAuditAsync(
        Guid serverId,
        Guid? commandId,
        Actor actor,
        string decision,
        string reasonCode,
        string? action,
        string? target,
        CancellationToken cancellationToken)
        => await audit.WriteAsync(
            "server.command.approval_denied",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new
            {
                commandId,
                decision,
                reason = reasonCode,
                action,
                target,
            }),
            actor.IpAddress,
            cancellationToken,
            result: "failure");

    internal async Task<bool> CanDecideAsync(ServerCommand command, Actor actor, CancellationToken cancellationToken)
    {
        if (actor.Id is null)
        {
            return false;
        }

        if (actor.Id != command.RequestedByUserId)
        {
            return true;
        }

        // 平台只有一名可审批管理员时，允许其本人确认；存在其他审批人时保持双人规则。
        return !await approvalPeers.HasOtherApproverAsync(actor.Id.Value, cancellationToken);
    }

    private async Task ExpirePendingCommandAsync(
        Guid serverId,
        Guid commandId,
        string reason,
        CancellationToken cancellationToken)
    {
        var command = await db.ServerCommands.FirstOrDefaultAsync(
            x => x.Id == commandId && x.ServerId == serverId,
            cancellationToken);

        if (command is null || command.Status != ServerCommandStatuses.PendingApproval)
        {
            return;
        }

        var now = clock.UtcNow;
        command.Status = ServerCommandStatuses.Failed;
        command.Reason = WithDecisionNote(command.Reason, reason);
        command.CompletedAt = now;
        command.UpdatedAt = now;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteCompletedFailureAuditAsync(command, reason, "approval_expired", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    internal Task WriteCompletedFailureAuditAsync(
        ServerCommand command,
        string reason,
        string source,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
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
                source,
            }),
            null,
            cancellationToken,
            actorType: "system",
            result: "failure");

    /// <summary>可靠下发取消指令：等待有界出站队列，5 秒超时后按尽力而为返回。</summary>
    internal async Task<bool> NotifyAgentCancelAsync(
        Guid serverId,
        Guid commandId,
        string reason,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            await hub.SendAsync(serverId, new ServerMessage
            {
                CancelRequest = new CancelRequest
                {
                    RequestId = commandId.ToString("N"),
                    Reason = reason,
                },
            }, timeout.Token);
            return true;
        }
        catch (BusinessErrorException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    internal static void MarkCancelled(ServerCommand command, string reason, DateTimeOffset now)
    {
        command.Status = ServerCommandStatuses.Failed;
        command.Reason = WithDecisionNote(command.Reason, reason);
        command.CompletedAt = now;
        command.UpdatedAt = now;
    }

    /// <summary>服务器停用/只读切换时收敛未终态命令；返回被收敛的命令，调用方须在事务提交后通知代理取消运行中的命令。</summary>
    internal async Task<List<ServerCommand>> FailBlockedByServerStateAsync(
        Guid serverId,
        bool disabled,
        bool readOnly,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var commands = await db.ServerCommands
            .Where(x => x.ServerId == serverId
                        && (x.Status == ServerCommandStatuses.PendingApproval
                            || x.Status == ServerCommandStatuses.Queued
                            || x.Status == ServerCommandStatuses.Running))
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        var reason = disabled
            ? "服务器已停用，未执行的命令已取消。"
            : "服务器已切换为只读，命令已取消。";
        var cancelled = new List<ServerCommand>();

        foreach (var command in commands)
        {
            if (!disabled && ServerActions.IsReadOnlyAllowed(command.Action))
            {
                continue;
            }

            MarkCancelled(command, reason, now);
            cancelled.Add(command);
        }

        if (cancelled.Count == 0)
        {
            return cancelled;
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var command in cancelled)
        {
            await audit.WriteAsync(
                "server.command.completed",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new
                {
                    command.Id,
                    command.Action,
                    command.Target,
                    command.Status,
                    reason,
                    source = disabled ? "server_disabled" : "server_read_only",
                }),
                actor.IpAddress,
                cancellationToken,
                result: "failure");
        }

        return cancelled;
    }

    public async Task<ServerCommandResponse> CancelAsync(
        Guid serverId,
        Guid commandId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);
        var command = await GetCommandAsync(serverId, commandId, cancellationToken);

        if (command.Status is not (
                ServerCommandStatuses.PendingApproval
                or ServerCommandStatuses.Queued
                or ServerCommandStatuses.Running))
        {
            throw BusinessErrorException.Conflict("invalid_transition", "命令已结束，不能取消。");
        }

        var previous = command.Status;
        var wasRunning = previous == ServerCommandStatuses.Running;
        MarkCancelled(command, "用户已取消。", clock.UtcNow);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.command.cancelled",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new
                {
                    command.Id,
                    command.Action,
                    command.Target,
                    previousStatus = previous,
                    command.Status,
                }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        if (wasRunning)
        {
            await NotifyAgentCancelAsync(serverId, commandId, "cancelled", CancellationToken.None);
        }

        return ToResponse(command);
    }
}
