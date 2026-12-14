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
    public async Task<ServerCommandListResponse> ListAsync(
        Guid serverId,
        int? limit,
        string? cursor,
        string? status,
        DateTimeOffset? since,
        DateTimeOffset? until,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        var take = ServerPaging.Normalize(limit);
        var position = ServerCursor.ParseOrThrow(cursor);

        IQueryable<ServerCommand> query = position is { } p
            ? db.ServerCommands
                .FromSqlInterpolated($"""
                    SELECT * FROM server.server_commands
                    WHERE server_id = {serverId} AND (requested_at, id) < ({p.Timestamp}, {p.Id})
                    """)
                .AsNoTracking()
            : db.ServerCommands.AsNoTracking();

        query = query.Where(x => x.ServerId == serverId);

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!ServerCommandStatuses.IsValid(status))
            {
                throw BusinessErrorException.Invalid("validation_failed", "命令状态过滤值不合法。");
            }

            query = query.Where(x => x.Status == status);
        }

        if (since is { } from)
        {
            query = query.Where(x => x.RequestedAt >= from);
        }

        if (until is { } to)
        {
            query = query.Where(x => x.RequestedAt <= to);
        }

        var rows = await query
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .Take(take + 1)
            .Select(x => new ServerCommandSummaryResponse(
                x.Id,
                x.ServerId,
                x.Action,
                x.Target,
                x.Status,
                x.ApprovalRequired,
                x.RequestedByUserId,
                x.RequestedByName,
                x.RequestedAt,
                x.ApprovedByUserId,
                x.ApprovedByName,
                x.ApprovedAt,
                x.StartedAt,
                x.CompletedAt,
                x.ExitCode,
                x.Reason))
            .ToListAsync(cancellationToken);

        var nextCursor = ServerPaging.NextCursor(rows, take, x => x.RequestedAt, x => x.Id);

        if (rows.Count > take)
        {
            rows.RemoveAt(take);
        }

        return new ServerCommandListResponse(rows, nextCursor);
    }

    public async Task<ServerCommandResponse> GetAsync(
        Guid serverId,
        Guid commandId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var command = await GetCommandAsync(serverId, commandId, cancellationToken);

        await audit.WriteAsync(
            "server.command.read",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { commandId, command.Action, command.Status }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(command);
    }

    public async Task<ServerCommandResponse> CreateAsync(
        Guid serverId,
        CreateServerCommandRequest request,
        string? idempotencyKey,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var normalizedKey = NormalizeIdempotencyKey(idempotencyKey);
        var requestedAction = (request.Action ?? string.Empty).Trim();
        var requestedTarget = NormalizeTarget(requestedAction, request.Target);
        var requestedReason = Trim(request.Reason, 500);
        var requestedParams = NormalizeParameters(requestedAction, request.ParametersJson);

        var existing = await db.ServerCommands
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ServerId == serverId && x.IdempotencyKey == normalizedKey,
                cancellationToken);

        if (existing is not null)
        {
            var sameRequest = string.Equals(existing.Action, requestedAction, StringComparison.Ordinal)
                              && string.Equals(existing.Target, requestedTarget, StringComparison.Ordinal)
                              && string.Equals(existing.Reason ?? string.Empty, requestedReason ?? string.Empty, StringComparison.Ordinal)
                              && string.Equals(existing.ParametersJson ?? string.Empty, requestedParams ?? string.Empty, StringComparison.Ordinal);

            if (!sameRequest)
            {
                throw BusinessErrorException.Conflict(
                    "idempotency_conflict",
                    "同一 Idempotency-Key 已用于不同的请求内容。");
            }

            return ToResponse(existing);
        }

        var server = await GetServerAsync(serverId, cancellationToken);
        var action = ValidateAction(request.Action);

        if (server.Status != ServerStatuses.Active)
        {
            throw BusinessErrorException.Conflict("server_disabled", "服务器已停用，禁止执行控制动作。");
        }

        if (!ServerActions.IsReadOnlyAllowed(action) && server.ReadOnly)
        {
            throw BusinessErrorException.Conflict("server_read_only", "服务器处于只读模式，禁止执行控制动作。");
        }

        var approvalRequired = ServerActions.RequiresApproval(action, ReadList(server.ApprovalActions));
        var now = clock.UtcNow;

        var command = new ServerCommand
        {
            Id = Guid.CreateVersion7(),
            ServerId = serverId,
            Action = action,
            Target = requestedTarget,
            Status = approvalRequired
                ? ServerCommandStatuses.PendingApproval
                : ServerCommandStatuses.Queued,
            ApprovalRequired = approvalRequired,
            RequestedByUserId = actor.Id,
            RequestedByName = Trim(actor.Name, 128),
            RequestedAt = now,
            Reason = requestedReason,
            ParametersJson = requestedParams,
            IdempotencyKey = normalizedKey,
            UpdatedAt = now,
        };

        db.ServerCommands.Add(command);

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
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

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            var stored = await db.ServerCommands
                .AsNoTracking()
                .FirstAsync(x => x.ServerId == serverId && x.IdempotencyKey == normalizedKey, cancellationToken);

            return ToResponse(stored);
        }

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
        var command = await PrepareApproveAsync(serverId, commandId, actor, cancellationToken);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);
            await WriteApproveAuditAsync(command, actor, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await dispatcher.DispatchAsync(command, cancellationToken);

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

        if (actor.Id is null || actor.Id == command.RequestedByUserId)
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

        var now = clock.UtcNow;
        command.Status = ServerCommandStatuses.Queued;
        command.ApprovedByUserId = actor.Id;
        command.ApprovedByName = Trim(actor.Name, 128);
        command.ApprovedAt = now;
        command.UpdatedAt = now;

        // 审批通过不清空 Reason：申请原因要一直保留在命令记录里。
        return command;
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
        var command = await PrepareRejectAsync(serverId, commandId, reason, actor, cancellationToken);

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

        if (actor.Id is null || actor.Id == command.RequestedByUserId)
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

    /// <summary>代理重连后补发排队命令。</summary>
    public Task DispatchQueuedAsync(Guid serverId, CancellationToken cancellationToken)
        => dispatcher.DispatchQueuedAsync(serverId, cancellationToken);

    public async Task HandleResultAsync(
        Guid serverId,
        CommandResult result,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(result.CommandId, out var commandId))
        {
            return;
        }

        // 结果必须绑定上报连接与 running 状态；否则拒绝改写，避免伪造或重放终态。
        var command = await db.ServerCommands.FirstOrDefaultAsync(
            x => x.Id == commandId
                 && x.ServerId == serverId
                 && x.Status == ServerCommandStatuses.Running,
            cancellationToken);

        if (command is null)
        {
            return;
        }

        var now = clock.UtcNow;
        var lower = command.StartedAt ?? command.RequestedAt;
        var reported = result.CompletedAtUnix > 0
            ? DateTimeOffset.FromUnixTimeSeconds(result.CompletedAtUnix)
            : now;
        var completedAt = reported < lower ? lower : reported > now ? now : reported;

        command.Status = result.Success
            ? ServerCommandStatuses.Succeeded
            : ServerCommandStatuses.Failed;
        var errorCode = result.ErrorCode?.Trim();
        command.ExitCode = result.ExitCode;
        command.Output = Trim(result.Output, MaxOutputLength);
        command.Error = Trim(
            string.IsNullOrEmpty(errorCode)
                ? result.Error
                : string.IsNullOrWhiteSpace(result.Error)
                    ? errorCode
                    : $"[{errorCode}] {result.Error}",
            MaxOutputLength);
        command.CompletedAt = completedAt;
        command.UpdatedAt = now;

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.command.completed",
                command.ApprovedByUserId ?? command.RequestedByUserId,
                command.ApprovedByName ?? command.RequestedByName,
                "server",
                command.ServerId.ToString(),
                JsonSerializer.Serialize(new { command.Id, command.Action, command.Status, command.ExitCode }),
                null,
                cancellationToken,
                actorType: "agent");

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // 对账或人工操作已先一步收敛该命令，保留既有终态。
        }

        // 终态释放了任务并发槽位：立即补发该服务器上的排队命令，避免等 15s 泵。
        try
        {
            await dispatcher.DispatchQueuedAsync(serverId, CancellationToken.None);
        }
        catch (Exception)
        {
            // 补发失败由后台泵重试，不影响命令终态。
        }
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

    private static string? NormalizeIdempotencyKey(string? value)
    {
        var key = (value ?? string.Empty).Trim();

        if (key.Length == 0)
        {
            throw BusinessErrorException.InvalidField(
                "validation_failed",
                "Idempotency-Key",
                "创建命令必须提供 Idempotency-Key。");
        }

        if (key.Length > 64)
        {
            throw BusinessErrorException.InvalidField(
                "validation_failed",
                "Idempotency-Key",
                "幂等键长度不能超过 64 个字符。");
        }

        return key;
    }

    private static string NormalizeTarget(string action, string? target)
    {
        var value = (target ?? string.Empty).Trim();

        if (string.Equals(action, ServerActions.ProcessSignal, StringComparison.Ordinal))
        {
            if (!int.TryParse(value, out var pid) || pid <= 1)
            {
                throw BusinessErrorException.InvalidField(
                    "command_target_invalid",
                    "target",
                    "进程信号的目标必须是大于 1 的 PID。");
            }

            return pid.ToString();
        }

        return string.Equals(action, ServerActions.SyncInventory, StringComparison.Ordinal)
               && value.Length == 0
            ? "host"
            : RequireTarget(value);
    }
}
