using System.IO.Pipelines;
using System.Security.Cryptography;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerFileUploadService
{
    private async Task RecordUploadFailureAsync(
        Guid serverId,
        ServerFileTransfer transfer,
        BulkStream? stream,
        Task<AgentMessage>? responseTask,
        string path,
        long total,
        Actor actor,
        Exception exception)
    {
        transfer.Status = ServerFileTransferStatuses.Failed;
        transfer.SizeBytes = total;
        transfer.CompletedAt = clock.UtcNow;
        transfer.Error = exception.Message;

        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception saveError)
        {
            logger.LogWarning(saveError, "记录上传失败状态时出错。");
        }

        try
        {
            await audit.WriteAsync(
                "server.file.upload_failed",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { transfer.Id, path, total, error = exception.Message }),
                actor.IpAddress,
                CancellationToken.None,
                result: "failure");
        }
        catch (Exception auditError)
        {
            logger.LogWarning(auditError, "记录上传失败审计时出错。");
        }

        if (stream is not null)
        {
            try
            {
                await stream.SendErrorAsync("cancelled", exception.Message, CancellationToken.None);
            }
            catch (Exception)
            {
                // 通道已断开；代理会随流关闭回收临时文件。
            }
        }

        if (responseTask is { IsCompleted: false })
        {
            // 提前失败时仍观察控制流结果，避免超时后出现未观察异常。
            _ = responseTask.ContinueWith(
                task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously
                | TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }
    }

    private async Task<ServerFileTransfer> CreateTransferAsync(
        Guid serverId,
        string path,
        Guid? transferId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var transfer = new ServerFileTransfer
        {
            Id = transferId ?? Guid.CreateVersion7(),
            ServerId = serverId,
            Direction = ServerFileTransferDirections.Upload,
            Path = path,
            Status = ServerFileTransferStatuses.Pending,
            RequestedByUserId = actor.Id,
            RequestedByName = ServerCommandSupport.Trim(actor.Name, 128),
            StartedAt = clock.UtcNow,
        };

        db.ServerFileTransfers.Add(transfer);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex)
            when (transferId is not null && Cardo.Data.DbErrors.IsUniqueViolation(ex, out _))
        {
            throw new BusinessErrorException(409, "transfer_in_progress", "同一传输仍在进行中。");
        }

        return transfer;
    }

    /// <summary>等待代理最终结果；若 bulk 先失败（断线/取消），以该错误为准。</summary>
    private static async Task<AgentMessage> AwaitUploadResultAsync(
        Task<AgentMessage> responseTask,
        BulkStream stream)
    {
        var completed = await Task.WhenAny(responseTask, stream.Completion);

        if (completed == responseTask)
        {
            return await responseTask;
        }

        // 数据通道先失败：观察控制流结果任务，避免超时后出现未观察异常。
        _ = responseTask.ContinueWith(
            task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

        await stream.Completion;
        return await responseTask;
    }

    private async Task CompleteAsync(
        ServerFileTransfer transfer,
        string action,
        Actor actor,
        string path,
        long total,
        string sha256,
        CancellationToken cancellationToken,
        Func<ServerFileTransfer, Task>? onCompleted = null)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "server",
            transfer.ServerId.ToString(),
            JsonSerializer.Serialize(new { transfer.Id, path, total, sha256, transfer.Status }),
            actor.IpAddress,
            cancellationToken,
            result: transfer.Status == ServerFileTransferStatuses.Succeeded ? "success" : "failure");

        // 调用方补充的审计（如在线编辑）与上传台账落在同一事务。
        if (onCompleted is not null)
        {
            await onCompleted(transfer);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
