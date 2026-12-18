using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static Cardo.ServerControl.Services.ServerCommandSupport;

namespace Cardo.ServerControl.Services;

/// <summary>受控命令：白名单校验、审批策略、下发与终态回收。</summary>
public sealed partial class ServerCommandService(
    CardoDbContext db,
    ServerCommandDispatcher dispatcher,
    ServerAgentSessionHub hub,
    IApprovalPeerDirectory approvalPeers,
    IOptions<ServerRecordingOptions> options,
    AuditEventWriter audit,
    IClock clock,
    ServerAgentRuntimeStore runtime)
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
                x.TaskId,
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
            if (existing.RequestedByUserId != actor.Id)
            {
                throw BusinessErrorException.Conflict(
                    "idempotency_conflict",
                    "同一 Idempotency-Key 已用于其他请求。");
            }

            if (!MatchesCommandRequest(existing, requestedAction, requestedTarget, requestedReason, requestedParams))
            {
                throw BusinessErrorException.Conflict(
                    "idempotency_conflict",
                    "同一 Idempotency-Key 已用于不同的请求内容。");
            }

            return ToResponse(existing);
        }

        var server = await GetServerAsync(serverId, cancellationToken);
        var action = ValidateAction(request.Action);
        ValidateActionTarget(action, requestedTarget);

        if (server.Status != ServerStatuses.Active)
        {
            await WriteDeniedAuditAsync(
                serverId,
                null,
                actor,
                "create",
                "server_disabled",
                action,
                requestedTarget,
                cancellationToken);
            throw BusinessErrorException.Conflict("server_disabled", "服务器已停用，禁止执行控制动作。");
        }

        if (!ServerActions.IsReadOnlyAllowed(action) && server.ReadOnly)
        {
            await WriteDeniedAuditAsync(
                serverId,
                null,
                actor,
                "create",
                "server_read_only",
                action,
                requestedTarget,
                cancellationToken);
            throw BusinessErrorException.Conflict("server_read_only", "服务器处于只读模式，禁止执行控制动作。");
        }

        var capabilityError = await ServerCapabilityGate.CheckCommandAsync(
            runtime,
            serverId,
            action,
            cancellationToken);
        if (capabilityError is not null)
        {
            await WriteDeniedAuditAsync(
                serverId,
                null,
                actor,
                "create",
                capabilityError.Code,
                action,
                requestedTarget,
                cancellationToken);
            throw capabilityError;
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
                JsonSerializer.Serialize(new
                {
                    command.Id,
                    command.Action,
                    command.Target,
                    approvalRequired,
                    parametersJson = Trim(requestedParams, 512),
                }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            var stored = await db.ServerCommands
                .AsNoTracking()
                .FirstAsync(x => x.ServerId == serverId && x.IdempotencyKey == normalizedKey, cancellationToken);

            if (stored.RequestedByUserId != actor.Id
                || !MatchesCommandRequest(stored, requestedAction, requestedTarget, requestedReason, requestedParams))
            {
                throw BusinessErrorException.Conflict(
                    "idempotency_conflict",
                    "同一 Idempotency-Key 已用于不同的请求内容。");
            }

            return ToResponse(stored);
        }

        if (!approvalRequired)
        {
            await dispatcher.DispatchAsync(command, cancellationToken);
            command = await db.ServerCommands
                .AsNoTracking()
                .FirstAsync(x => x.Id == command.Id, cancellationToken);
        }

        return ToResponse(command);
    }

}
