using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 批量、权限与压缩操作：与单文件操作写同一份传输台账，
/// 路径在面板侧规范化，符号链接逃逸仍由代理的 os.Root 兜底。
/// </summary>
public sealed partial class ServerFileExtendedService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit,
    IClock clock)
{
    private static readonly TimeSpan LongOperationTimeout = TimeSpan.FromSeconds(915);

    public Task<ServerFileOpResponse> BatchDeleteAsync(
        Guid serverId,
        ServerFileBatchRequest request,
        Actor actor,
        CancellationToken cancellationToken)
        => ExecuteAsync(
            serverId,
            "batch_delete",
            ServerFileExtendedSupport.NormalizePaths(request.Paths),
            destination: null,
            recursive: request.Recursive,
            mode: null,
            format: null,
            "server.file.batch_delete",
            actor,
            cancellationToken);

    public Task<ServerFileOpResponse> BatchMoveAsync(
        Guid serverId,
        ServerFileMoveRequest request,
        Actor actor,
        CancellationToken cancellationToken)
        => ExecuteAsync(
            serverId,
            "batch_move",
            ServerFileExtendedSupport.NormalizePaths(request.Paths),
            ServerPathPolicy.RequireWritablePath(request.Destination),
            recursive: false,
            mode: null,
            format: null,
            "server.file.batch_move",
            actor,
            cancellationToken);

    public Task<ServerFileOpResponse> ChmodAsync(
        Guid serverId,
        ServerFileChmodRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (request.Mode is not { } mode)
        {
            throw BusinessErrorException.InvalidField(
                "file_mode_invalid",
                "mode",
                "必须提供权限位。");
        }

        if (mode is < 0 or > 0x1FF)
        {
            throw BusinessErrorException.InvalidField(
                "file_mode_invalid",
                "mode",
                "权限位必须在 0000 到 0777 之间。");
        }

        return ExecuteAsync(
            serverId,
            "chmod",
            ServerFileExtendedSupport.NormalizePaths(request.Paths),
            destination: null,
            recursive: request.Recursive,
            mode: mode,
            format: null,
            "server.file.chmod",
            actor,
            cancellationToken);
    }

    public Task<ServerFileOpResponse> CompressAsync(
        Guid serverId,
        ServerFileCompressRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var format = ServerFileExtendedSupport.NormalizeFormat(request.Format);

        return ExecuteAsync(
            serverId,
            "compress",
            ServerFileExtendedSupport.NormalizePaths(request.Paths),
            ServerPathPolicy.RequireWritablePath(request.Destination),
            recursive: true,
            mode: null,
            format: format,
            "server.file.compress",
            actor,
            cancellationToken);
    }

    public Task<ServerFileOpResponse> ExtractAsync(
        Guid serverId,
        ServerFileExtractRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var path = ServerPathPolicy.RequireWritablePath(request.Path);
        var destination = string.IsNullOrWhiteSpace(request.Destination)
            ? null
            : ServerPathPolicy.RequireWritablePath(request.Destination);

        return ExecuteAsync(
            serverId,
            "extract",
            [path],
            destination,
            recursive: true,
            mode: null,
            format: ServerFileExtendedSupport.NormalizeFormat(request.Format),
            "server.file.extract",
            actor,
            cancellationToken);
    }

    private async Task<ServerFileOpResponse> ExecuteAsync(
        Guid serverId,
        string operation,
        IReadOnlyList<string> paths,
        string? destination,
        bool recursive,
        int? mode,
        string? format,
        string auditAction,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureNotReadOnly(server);

        if (paths.Count == 0)
        {
            throw BusinessErrorException.InvalidField(
                "file_path_invalid",
                "paths",
                "至少选择一个路径。");
        }

        var requestId = Guid.NewGuid().ToString("N");
        var displayPath = paths.Count == 1 ? paths[0] : $"{paths[0]} (+{paths.Count - 1})";

        // 先记账再执行：代理操作不可回滚，台账必须在副作用之前落库。
        var entity = new ServerFileTransfer
        {
            Id = Guid.Parse(requestId),
            ServerId = serverId,
            Direction = ServerFileTransferDirections.Operation,
            Path = displayPath.Length > 1024 ? displayPath[..1024] : displayPath,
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
                Path = paths[0],
                Destination = destination ?? string.Empty,
                Recursive = recursive,
                Mode = mode ?? 0,
                Format = format ?? string.Empty,
            },
        };

        foreach (var path in paths)
        {
            message.FileOpRequest.Paths.Add(path);
        }

        AgentMessage response;

        try
        {
            response = await hub.RequestAsync(
                serverId,
                requestId,
                message,
                LongOperationTimeout,
                cancellationToken);
        }
        catch (Exception exception)
        {
            var error = exception is BusinessErrorException business
                ? business.Message
                : exception.GetBaseException().Message;
            await FailRequestAsync(
                entity, serverId, auditAction, actor, paths, destination, mode, format, error, CancellationToken.None);
            throw;
        }

        if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileOp)
        {
            await FailRequestAsync(
                entity,
                serverId,
                auditAction,
                actor,
                paths,
                destination,
                mode,
                format,
                "代理返回了非预期的文件操作结果。",
                CancellationToken.None);
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的文件操作结果。");
        }

        var result = response.FileOp;
        entity.Status = result.Success
            ? ServerFileTransferStatuses.Succeeded
            : ServerFileTransferStatuses.Failed;
        entity.CompletedAt = clock.UtcNow;
        entity.Error = string.IsNullOrWhiteSpace(result.Error) ? null : result.Error;

        await using (var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None))
        {
            await db.SaveChangesAsync(CancellationToken.None);

            await audit.WriteAsync(
                auditAction,
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new
                {
                    paths,
                    destination,
                    mode,
                    format,
                    result.Success,
                    result.Error,
                }),
                actor.IpAddress,
                CancellationToken.None,
                result: result.Success ? "success" : "failure");

            await transaction.CommitAsync(CancellationToken.None);
        }

        if (!result.Success)
        {
            throw MapFileError(
                result.ErrorCode,
                string.IsNullOrWhiteSpace(result.Error) ? "文件操作失败。" : result.Error);
        }

        return new ServerFileOpResponse(true, displayPath, null);
    }
}
