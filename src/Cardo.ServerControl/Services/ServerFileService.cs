using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>文件浏览与目录操作：能力开关 + 路径策略 + 代理端符号链接逃逸兜底。</summary>
public sealed class ServerFileService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit,
    IOptions<ServerRecordingOptions> options,
    IClock clock)
{
    public async Task<ServerFileListResponse> ListAsync(
        Guid serverId,
        string? path,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureFilesEnabled(server);

        var normalized = ServerPathPolicy.Normalize(path);
        var requestId = Guid.NewGuid().ToString("N");
        var message = new ServerMessage
        {
            FileListRequest = new FileListRequest { RequestId = requestId, Path = normalized },
        };

        var response = await hub.RequestAsync(serverId, requestId, message, cancellationToken);
        if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileList)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的文件列表。");
        }

        var result = response.FileList;
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            throw new BusinessErrorException(502, "agent_file_error", result.Error);
        }

        if (options.Value.AuditFileBrowsing)
        {
            await audit.WriteAsync(
                "server.file.list",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { path = result.Path, entries = result.Entries.Count }),
                actor.IpAddress,
                cancellationToken);
        }

        return new ServerFileListResponse(
            serverId,
            result.Path,
            result.Entries.Select(entry => new ServerFileEntryResponse(
                entry.Name,
                entry.Path,
                entry.IsDirectory,
                entry.Size,
                entry.ModifiedAtUnix > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(entry.ModifiedAtUnix)
                    : null,
                entry.Mode)).ToList(),
            result.Truncated);
    }

    public async Task<ServerFileTransferListResponse> ListTransfersAsync(
        Guid serverId,
        int? limit,
        string? cursor,
        string? status,
        DateTimeOffset? since,
        DateTimeOffset? until,
        CancellationToken cancellationToken)
    {
        await RequireServerAsync(db, serverId, cancellationToken);

        var take = ServerPaging.Normalize(limit, ServerPaging.MaxTransferLimit);
        var position = ServerCursor.ParseOrThrow(cursor);

        IQueryable<ServerFileTransfer> query = position is { } p
            ? db.ServerFileTransfers
                .FromSqlInterpolated($"""
                    SELECT * FROM server.file_transfers
                    WHERE server_id = {serverId} AND (started_at, id) < ({p.Timestamp}, {p.Id})
                    """)
                .AsNoTracking()
            : db.ServerFileTransfers.AsNoTracking();

        query = query.Where(x => x.ServerId == serverId);

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(x => x.Status == status);
        }

        if (since is { } from)
        {
            query = query.Where(x => x.StartedAt >= from);
        }

        if (until is { } to)
        {
            query = query.Where(x => x.StartedAt <= to);
        }

        var rows = await query
            .OrderByDescending(x => x.StartedAt)
            .ThenByDescending(x => x.Id)
            .Take(take + 1)
            .ToListAsync(cancellationToken);

        var nextCursor = ServerPaging.NextCursor(rows, take, x => x.StartedAt, x => x.Id);

        if (rows.Count > take)
        {
            rows.RemoveAt(take);
        }

        return new ServerFileTransferListResponse(
            rows.Select(ToResponse).ToList(),
            nextCursor);
    }

    public async Task<ServerFileOpResponse> MkdirAsync(
        Guid serverId,
        ServerFileOpRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureNotReadOnly(server);

        var path = ServerPathPolicy.RequireWritablePath(request.Path);

        return await ExecuteOpAsync(serverId, "mkdir", path, null, false, "server.file.mkdir", actor, cancellationToken);
    }

    public async Task<ServerFileOpResponse> RenameAsync(
        Guid serverId,
        ServerFileOpRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureNotReadOnly(server);

        var path = ServerPathPolicy.RequireWritablePath(request.Path);
        var destination = ServerPathPolicy.RequireWritablePath(request.Destination);

        return await ExecuteOpAsync(
            serverId,
            "rename",
            path,
            destination,
            false,
            "server.file.rename",
            actor,
            cancellationToken);
    }

    public async Task<ServerFileOpResponse> DeleteAsync(
        Guid serverId,
        ServerFileOpRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureNotReadOnly(server);

        var path = ServerPathPolicy.RequireWritablePath(request.Path);

        return await ExecuteOpAsync(
            serverId,
            "delete",
            path,
            null,
            request.Recursive,
            "server.file.delete",
            actor,
            cancellationToken);
    }

    private async Task<ServerFileOpResponse> ExecuteOpAsync(
        Guid serverId,
        string operation,
        string path,
        string? destination,
        bool recursive,
        string auditAction,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var requestId = Guid.NewGuid().ToString("N");

        // 先记账再执行：代理操作不可回滚，台账必须在副作用之前落库。
        var entity = new ServerFileTransfer
        {
            Id = Guid.Parse(requestId),
            ServerId = serverId,
            Direction = ServerFileTransferDirections.Operation,
            Path = path,
            Status = ServerFileTransferStatuses.Pending,
            RequestedByUserId = actor.Id,
            RequestedByName = ServerCommandSupport.Trim(actor.Name, 128),
            StartedAt = clock.UtcNow,
        };

        db.ServerFileTransfers.Add(entity);
        await db.SaveChangesAsync(cancellationToken);

        var message = new ServerMessage
        {
            FileOpRequest = new FileOpRequest
            {
                RequestId = requestId,
                Operation = operation,
                Path = path,
                Destination = destination ?? string.Empty,
                Recursive = recursive,
            },
        };

        var response = await hub.RequestAsync(serverId, requestId, message, cancellationToken);
        if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileOp)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的文件操作结果。");
        }

        var result = response.FileOp;
        entity.Status = result.Success
            ? ServerFileTransferStatuses.Succeeded
            : ServerFileTransferStatuses.Failed;
        entity.CompletedAt = clock.UtcNow;
        entity.Error = string.IsNullOrWhiteSpace(result.Error) ? null : result.Error;

        // 代理已执行，台账与审计用 None 写入，避免客户端断线导致状态丢失。
        await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
        await db.SaveChangesAsync(CancellationToken.None);

        await audit.WriteAsync(
            auditAction,
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { path, destination, result.Success, result.Error }),
            actor.IpAddress,
            CancellationToken.None);

        await transaction.CommitAsync(CancellationToken.None);

        if (!result.Success)
        {
            var error = string.IsNullOrWhiteSpace(result.Error) ? "文件操作失败。" : result.Error;

            if (operation == "rename" && error.Contains("已存在", StringComparison.Ordinal))
            {
                throw BusinessErrorException.Conflict("file_exists", "目标路径已存在，未执行重命名。");
            }

            throw new BusinessErrorException(502, "agent_file_error", error);
        }

        return new ServerFileOpResponse(true, path, null);
    }
}
