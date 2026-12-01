using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>文件浏览与目录操作：服务端路径策略 + 代理端符号链接逃逸兜底。</summary>
public sealed class ServerFileService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<ServerFileListResponse> ListAsync(
        Guid serverId,
        string? path,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        var normalized = ServerPathPolicy.Normalize(path);
        ServerPathPolicy.EnsureReadable(normalized, ReadRoots(server));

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
                entry.Mode)).ToList());
    }

    public async Task<ServerFileOpResponse> MkdirAsync(
        Guid serverId,
        ServerFileOpRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureNotReadOnly(server);

        var roots = ReadRoots(server);
        var path = ServerPathPolicy.RequireWritablePath(request.Path, roots);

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

        var roots = ReadRoots(server);
        var path = ServerPathPolicy.RequireWritablePath(request.Path, roots);
        var destination = ServerPathPolicy.RequireWritablePath(request.Destination, roots);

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

        var path = ServerPathPolicy.RequireWritablePath(request.Path, ReadRoots(server));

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
        var entity = new Cardo.Data.Entities.ServerFileTransfer
        {
            Id = Guid.Parse(requestId),
            ServerId = serverId,
            Direction = Cardo.Data.Entities.ServerFileTransferDirections.Operation,
            Path = path,
            Status = result.Success
                ? Cardo.Data.Entities.ServerFileTransferStatuses.Succeeded
                : Cardo.Data.Entities.ServerFileTransferStatuses.Failed,
            RequestedByUserId = actor.Id,
            RequestedByName = ServerCommandSupport.Trim(actor.Name, 128),
            StartedAt = clock.UtcNow,
            CompletedAt = clock.UtcNow,
            Error = string.IsNullOrWhiteSpace(result.Error) ? null : result.Error,
        };

        // 目录操作仍记入传输账本，便于统一审计；文件传输表按方向登记。
        db.ServerFileTransfers.Add(entity);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            auditAction,
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { path, destination, result.Success, result.Error }),
            actor.IpAddress,
            cancellationToken);

        return new ServerFileOpResponse(result.Success, path, string.IsNullOrWhiteSpace(result.Error) ? null : result.Error);
    }
}
