using System.Text;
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
            throw MapListError(result.Error);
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

    /// <summary>读取文本文件内容用于在线编辑；超过 2MB、二进制或非 UTF-8 一律只读。</summary>
    public async Task<ServerFileContentResponse> ReadContentAsync(
        Guid serverId,
        string? path,
        Actor actor,
        CancellationToken cancellationToken)
    {
        const int maxBytes = 2 * 1024 * 1024;

        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureFilesEnabled(server);

        var normalized = ServerPathPolicy.Normalize(path);
        var requestId = Guid.NewGuid().ToString("N");
        var message = new ServerMessage
        {
            FileReadRequest = new FileReadRequest
            {
                RequestId = requestId,
                Path = normalized,
                MaxBytes = maxBytes,
            },
        };

        var response = await hub.RequestAsync(serverId, requestId, message, cancellationToken);
        if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileRead)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的文件读取结果。");
        }

        var result = response.FileRead;
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            await audit.WriteAsync(
                "server.file.read",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new
                {
                    path = result.Path,
                    errorCode = result.ErrorCode,
                    error = result.Error,
                }),
                actor.IpAddress,
                cancellationToken);

            throw MapFileError(result.ErrorCode, result.Error);
        }

        var readOnly = result.Truncated || result.Binary
                       || result.Encoding is "non-utf8" or "binary";
        string? content = null;

        if (!readOnly)
        {
            try
            {
                var data = result.Data.ToByteArray();
                var offset = result.HasBom && data.Length >= 3 ? 3 : 0;
                content = new UTF8Encoding(false, true).GetString(data, offset, data.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                readOnly = true;
            }
        }

        await audit.WriteAsync(
            "server.file.read",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { path = result.Path, size = result.Size, result.Truncated }),
            actor.IpAddress,
            cancellationToken);

        return new ServerFileContentResponse(
            result.Path,
            content,
            string.IsNullOrWhiteSpace(result.Sha256) ? null : result.Sha256,
            result.Size,
            result.Truncated,
            readOnly,
            result.Encoding,
            result.HasBom,
            result.Crlf);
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

        // 代理侧同一操作的上限是 300s（递归 600s）；这里留 15s 传输余量，
        // 保证代理自己的超时结果先到达，避免“面板已 504、代理仍在执行”。
        var timeout = TimeSpan.FromSeconds(recursive ? 615 : 315);
        var response = await hub.RequestAsync(serverId, requestId, message, timeout, cancellationToken);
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

            throw MapFileError(result.ErrorCode, error);
        }

        return new ServerFileOpResponse(true, path, null);
    }

    private static BusinessErrorException MapListError(string error)
    {
        // FileListResult 没有独立错误码字段，代理用 "code: message" 前缀传递可映射码。
        var separator = error.IndexOf(':');
        if (separator > 0
            && error[..separator] is "quota_exceeded" or "read_only" or "files_disabled"
                or "path_not_allowed" or "timeout" or "cancelled")
        {
            var code = error[..separator];
            var message = error[(separator + 1)..].Trim();

            return code switch
            {
                "quota_exceeded" => new BusinessErrorException(429, "quota_exceeded", message),
                "read_only" => BusinessErrorException.Conflict("read_only", message),
                "files_disabled" => BusinessErrorException.Forbidden("files_disabled", message),
                "path_not_allowed" => BusinessErrorException.Forbidden("path_not_allowed", message),
                "timeout" => new BusinessErrorException(504, "agent_timeout", message),
                _ => new BusinessErrorException(409, "cancelled", message),
            };
        }

        return new BusinessErrorException(502, "agent_file_error", error);
    }

    private static BusinessErrorException MapFileError(string? code, string message)
        => code switch
        {
            "path_not_allowed" => BusinessErrorException.Forbidden("path_not_allowed", message),
            "files_disabled" => BusinessErrorException.Forbidden("files_disabled", message),
            "read_only" => BusinessErrorException.Conflict("read_only", message),
            "not_found" => BusinessErrorException.NotFound("文件"),
            "invalid_request" => BusinessErrorException.Invalid("invalid_request", message),
            "file_conflict" => BusinessErrorException.Conflict("file_conflict", message),
            "file_exists" => BusinessErrorException.Conflict("file_exists", message),
            "quota_exceeded" => new BusinessErrorException(429, "quota_exceeded", message),
            "bulk_unavailable" => new BusinessErrorException(409, "bulk_unavailable", message),
            "timeout" => new BusinessErrorException(504, "agent_timeout", message),
            "cancelled" => new BusinessErrorException(409, "cancelled", message),
            _ => new BusinessErrorException(502, "agent_file_error", message),
        };
}
