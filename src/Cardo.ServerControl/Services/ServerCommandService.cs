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

/// <summary>受控命令：白名单校验、审批策略、下发与终态回收。</summary>
public sealed class ServerCommandService(
    CardoDbContext db,
    ServerCommandDispatcher dispatcher,
    AuditEventWriter audit,
    IClock clock)
{
    private const int MaxOutputLength = 16384;

    public async Task<ServerCommandListResponse> ListAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        var rows = await db.ServerCommands
            .AsNoTracking()
            .Where(x => x.ServerId == serverId)
            .OrderByDescending(x => x.RequestedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        return new ServerCommandListResponse(rows.Select(ToResponse).ToList());
    }

    public async Task<ServerCommandResponse> CreateAsync(
        Guid serverId,
        CreateServerCommandRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await GetServerAsync(serverId, cancellationToken);
        var action = ValidateAction(request.Action);

        if (server.Status != ServerStatuses.Active)
        {
            throw BusinessErrorException.Invalid("server_disabled", "服务器已停用，禁止执行控制动作。");
        }

        if (!ServerActions.IsReadOnlyAllowed(action) && server.ReadOnly)
        {
            throw BusinessErrorException.Invalid("server_read_only", "服务器处于只读模式，禁止执行控制动作。");
        }

        var approvalRequired = ServerActions.RequiresApproval(action, ReadList(server.ApprovalActions));
        var now = clock.UtcNow;

        var command = new ServerCommand
        {
            Id = Guid.CreateVersion7(),
            ServerId = serverId,
            Action = action,
            Target = action == ServerActions.SyncInventory && string.IsNullOrWhiteSpace(request.Target)
                ? "host"
                : RequireTarget(request.Target),
            Status = approvalRequired
                ? ServerCommandStatuses.PendingApproval
                : ServerCommandStatuses.Queued,
            ApprovalRequired = approvalRequired,
            RequestedByUserId = actor.Id,
            RequestedByName = Trim(actor.Name, 128),
            RequestedAt = now,
            Reason = Trim(request.Reason, 500),
            UpdatedAt = now,
        };

        db.ServerCommands.Add(command);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.command.requested",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { command.Id, command.Action, command.Target, approvalRequired }),
            actor.IpAddress,
            cancellationToken);

        if (!approvalRequired)
        {
            await dispatcher.DispatchAsync(command, cancellationToken);
        }

        return ToResponse(command);
    }

    public async Task<ServerCommandResponse> ApproveAsync(
        Guid serverId,
        Guid commandId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await GetServerAsync(serverId, cancellationToken);
        var command = await GetCommandAsync(serverId, commandId, cancellationToken);

        if (command.Status != ServerCommandStatuses.PendingApproval)
        {
            throw BusinessErrorException.Conflict("command_not_pending", "命令不在待审批状态。");
        }

        if (actor.Id is null || actor.Id == command.RequestedByUserId)
        {
            throw BusinessErrorException.Invalid("approval_self_forbidden", "申请人不能批准自己的命令。");
        }

        if (server.ReadOnly && !ServerActions.IsReadOnlyAllowed(command.Action))
        {
            throw BusinessErrorException.Invalid("server_read_only", "服务器处于只读模式，禁止执行控制动作。");
        }

        var now = clock.UtcNow;
        command.Status = ServerCommandStatuses.Queued;
        command.ApprovedByUserId = actor.Id;
        command.ApprovedByName = Trim(actor.Name, 128);
        command.ApprovedAt = now;
        command.UpdatedAt = now;
        command.Reason = null;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.command.approved",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { command.Id, command.Action, command.Target }),
            actor.IpAddress,
            cancellationToken);

        await dispatcher.DispatchAsync(command, cancellationToken);

        return ToResponse(command);
    }

    public async Task<ServerCommandResponse> RejectAsync(
        Guid serverId,
        Guid commandId,
        string? reason,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var command = await GetCommandAsync(serverId, commandId, cancellationToken);

        if (command.Status != ServerCommandStatuses.PendingApproval)
        {
            throw BusinessErrorException.Conflict("command_not_pending", "命令不在待审批状态。");
        }

        var now = clock.UtcNow;
        command.Status = ServerCommandStatuses.Rejected;
        command.ApprovedByUserId = actor.Id;
        command.ApprovedByName = Trim(actor.Name, 128);
        command.ApprovedAt = now;
        command.Reason = Trim(reason, 500) ?? "审批被拒绝。";
        command.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.command.rejected",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { command.Id, command.Action, command.Target, command.Reason }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(command);
    }

    /// <summary>代理重连后补发排队命令。</summary>
    public Task DispatchQueuedAsync(Guid serverId, CancellationToken cancellationToken)
        => dispatcher.DispatchQueuedAsync(serverId, cancellationToken);

    public async Task HandleResultAsync(CommandResult result, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(result.CommandId, out var commandId))
        {
            return;
        }

        var command = await db.ServerCommands.FirstOrDefaultAsync(
            x => x.Id == commandId,
            cancellationToken);

        if (command is null)
        {
            return;
        }

        var completedAt = result.CompletedAtUnix > 0
            ? DateTimeOffset.FromUnixTimeSeconds(result.CompletedAtUnix)
            : clock.UtcNow;

        command.Status = result.Success
            ? ServerCommandStatuses.Succeeded
            : ServerCommandStatuses.Failed;
        command.ExitCode = result.ExitCode;
        command.Output = Trim(result.Output, MaxOutputLength);
        command.Error = Trim(result.Error, MaxOutputLength);
        command.CompletedAt = completedAt;
        command.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.command.completed",
            command.ApprovedByUserId ?? command.RequestedByUserId,
            command.ApprovedByName ?? command.RequestedByName,
            "server",
            command.ServerId.ToString(),
            JsonSerializer.Serialize(new { command.Id, command.Action, command.Status, command.ExitCode }),
            null,
            cancellationToken);
    }

    private async Task<ServerNode> GetServerAsync(Guid serverId, CancellationToken cancellationToken)
        => await db.Servers.FirstOrDefaultAsync(
               x => x.Id == serverId && x.DeletedAt == null,
               cancellationToken)
           ?? throw BusinessErrorException.NotFound("服务器");

    private async Task EnsureServerAsync(Guid serverId, CancellationToken cancellationToken)
        => _ = await GetServerAsync(serverId, cancellationToken);

    private async Task<ServerCommand> GetCommandAsync(
        Guid serverId,
        Guid commandId,
        CancellationToken cancellationToken)
        => await db.ServerCommands.FirstOrDefaultAsync(
               x => x.Id == commandId && x.ServerId == serverId,
               cancellationToken)
           ?? throw BusinessErrorException.NotFound("命令");
}
