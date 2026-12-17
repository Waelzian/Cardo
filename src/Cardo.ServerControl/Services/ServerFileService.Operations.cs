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

public sealed partial class ServerFileService
{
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
        AgentMessage response;
        try
        {
            response = await hub.RequestAsync(serverId, requestId, message, timeout, cancellationToken);
        }
        catch (Exception exception)
        {
            var error = exception is BusinessErrorException business
                ? business.Message
                : exception.GetBaseException().Message;
            entity.Status = ServerFileTransferStatuses.Failed;
            entity.CompletedAt = clock.UtcNow;
            entity.Error = error;
            await db.SaveChangesAsync(CancellationToken.None);
            await audit.WriteAsync(
                auditAction,
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { path, destination, success = false, error }),
                actor.IpAddress,
                CancellationToken.None,
                result: "failure");
            throw;
        }

        if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileOp)
        {
            entity.Status = ServerFileTransferStatuses.Failed;
            entity.CompletedAt = clock.UtcNow;
            entity.Error = "代理返回了非预期的文件操作结果。";
            await db.SaveChangesAsync(CancellationToken.None);
            await audit.WriteAsync(
                auditAction,
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { path, destination, success = false, error = entity.Error }),
                actor.IpAddress,
                CancellationToken.None,
                result: "failure");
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
            CancellationToken.None,
            result: result.Success ? "success" : "failure");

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
}
