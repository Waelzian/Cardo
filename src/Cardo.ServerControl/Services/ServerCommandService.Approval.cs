using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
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
    public async Task<ServerCommandResponse> ApproveAsync(
        Guid serverId,
        Guid commandId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        ServerCommand command;
        try
        {
            command = await PrepareApproveAsync(serverId, commandId, actor, cancellationToken);
        }
        catch (BusinessErrorException ex) when (ex.Code == "forbidden")
        {
            await WriteDeniedAuditAsync(
                serverId,
                commandId,
                actor,
                "approve",
                "self_approval",
                null,
                null,
                cancellationToken);
            throw;
        }
        catch (BusinessErrorException ex) when (ex.Code == "approval_expired")
        {
            await ExpirePendingCommandAsync(serverId, commandId, "审批超时已过期。", cancellationToken);
            throw;
        }
        catch (BusinessErrorException ex) when (ex.Code is "server_disabled"
            or "server_read_only"
            or "capability_unavailable"
            or "not_supported")
        {
            await WriteDecisionDeniedAuditAsync(serverId, commandId, actor, "approve", ex.Code, cancellationToken);
            throw;
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
            await WriteApproveAuditAsync(command, actor, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await dispatcher.DispatchAsync(command, cancellationToken);
        command = await db.ServerCommands
            .AsNoTracking()
            .FirstAsync(x => x.Id == commandId, cancellationToken);

        return ToResponse(command);
    }

    /// <summary>校验并修改命令状态，不提交事务；供批量任务在同一事务内复用。</summary>
    internal async Task<ServerCommand> PrepareApproveAsync(
        Guid serverId,
        Guid commandId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await GetServerAsync(serverId, cancellationToken);
        var command = await GetCommandAsync(serverId, commandId, cancellationToken);

        if (command.Status != ServerCommandStatuses.PendingApproval)
        {
            throw BusinessErrorException.Conflict("invalid_transition", "命令不在待审批状态。");
        }

        var now = clock.UtcNow;
        if (command.RequestedAt.Add(PendingApprovalExpiry) <= now)
        {
            throw BusinessErrorException.Conflict("approval_expired", "审批已过期，请重新发起。");
        }

        if (!await CanDecideAsync(command, actor, cancellationToken))
        {
            throw BusinessErrorException.Forbidden(
                "forbidden",
                "申请人不能批准自己的命令。",
                new Dictionary<string, object?> { ["reason"] = "self_approval" });
        }

        if (server.Status != ServerStatuses.Active)
        {
            throw BusinessErrorException.Conflict("server_disabled", "服务器已停用，禁止执行控制动作。");
        }

        if (server.ReadOnly && !ServerActions.IsReadOnlyAllowed(command.Action))
        {
            throw BusinessErrorException.Conflict("server_read_only", "服务器处于只读模式，禁止执行控制动作。");
        }

        var capabilityError = await ServerCapabilityGate.CheckCommandAsync(
            runtime,
            serverId,
            command.Action,
            cancellationToken);
        if (capabilityError is not null)
        {
            throw capabilityError;
        }

        command.Status = ServerCommandStatuses.Queued;
        command.ApprovedByUserId = actor.Id;
        command.ApprovedByName = Trim(actor.Name, 128);
        command.ApprovedAt = now;
        command.UpdatedAt = now;

        // 审批通过不清空 Reason：申请原因要一直保留在命令记录里。
        return command;
    }

    private async Task WriteDecisionDeniedAuditAsync(
        Guid serverId,
        Guid commandId,
        Actor actor,
        string decision,
        string reasonCode,
        CancellationToken cancellationToken)
    {
        var command = await db.ServerCommands
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == commandId && x.ServerId == serverId,
                cancellationToken);

        await WriteDeniedAuditAsync(
            serverId,
            commandId,
            actor,
            decision,
            reasonCode,
            command?.Action,
            command?.Target,
            cancellationToken);
    }

    internal Task WriteApproveAuditAsync(
        ServerCommand command,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            "server.command.approved",
            actor.Id,
            actor.Name,
            "server",
            command.ServerId.ToString(),
            JsonSerializer.Serialize(new { command.Id, command.Action, command.Target }),
            actor.IpAddress,
            cancellationToken);

    public async Task<ServerCommandResponse> RejectAsync(
        Guid serverId,
        Guid commandId,
        string? reason,
        Actor actor,
        CancellationToken cancellationToken)
    {
        ServerCommand command;
        try
        {
            command = await PrepareRejectAsync(serverId, commandId, reason, actor, cancellationToken);
        }
        catch (BusinessErrorException ex) when (ex.Code == "forbidden")
        {
            await WriteDeniedAuditAsync(
                serverId,
                commandId,
                actor,
                "reject",
                "self_approval",
                null,
                null,
                cancellationToken);
            throw;
        }
        catch (BusinessErrorException ex) when (ex.Code is "server_disabled"
            or "server_read_only"
            or "capability_unavailable"
            or "not_supported")
        {
            await WriteDecisionDeniedAuditAsync(serverId, commandId, actor, "reject", ex.Code, cancellationToken);
            throw;
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
            await WriteRejectAuditAsync(command, actor, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return ToResponse(command);
    }

    /// <summary>校验并修改拒绝状态，不提交事务；供批量任务在同一事务内复用。</summary>
    internal async Task<ServerCommand> PrepareRejectAsync(
        Guid serverId,
        Guid commandId,
        string? reason,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var command = await GetCommandAsync(serverId, commandId, cancellationToken);

        if (command.Status != ServerCommandStatuses.PendingApproval)
        {
            throw BusinessErrorException.Conflict("invalid_transition", "命令不在待审批状态。");
        }

        if (!await CanDecideAsync(command, actor, cancellationToken))
        {
            throw BusinessErrorException.Forbidden(
                "forbidden",
                "申请人不能驳回自己的命令。",
                new Dictionary<string, object?> { ["reason"] = "self_approval" });
        }

        var now = clock.UtcNow;
        command.Status = ServerCommandStatuses.Rejected;
        command.ApprovedByUserId = actor.Id;
        command.ApprovedByName = Trim(actor.Name, 128);
        command.ApprovedAt = now;
        command.Reason = WithDecisionNote(
            command.Reason,
            Trim(reason, 500) ?? "审批被拒绝。");
        command.UpdatedAt = now;

        return command;
    }

    internal Task WriteRejectAuditAsync(
        ServerCommand command,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            "server.command.rejected",
            actor.Id,
            actor.Name,
            "server",
            command.ServerId.ToString(),
            JsonSerializer.Serialize(new { command.Id, command.Action, command.Target, command.Reason }),
            actor.IpAddress,
            cancellationToken);
}
