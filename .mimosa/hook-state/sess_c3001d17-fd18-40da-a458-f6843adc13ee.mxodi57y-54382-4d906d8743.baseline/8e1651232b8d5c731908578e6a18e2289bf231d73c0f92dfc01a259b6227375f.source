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

/// <summary>
/// 流式分块上传：直接消费 ASP.NET 的 <see cref="PipeReader"/>，按段计算 SHA-256，
/// 每块只做一次 protobuf 必需的拷贝；出站队列有界，代理变慢时请求体读取自然停顿。
/// </summary>
public sealed class ServerFileUploadService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    ServerConcurrencyLimiter limiter,
    AuditEventWriter audit,
    IClock clock,
    IOptions<ServerRecordingOptions> options,
    ILogger<ServerFileUploadService> logger)
{
    public async Task<ServerFileTransferResponse> UploadAsync(
        Guid serverId,
        string? path,
        PipeReader body,
        bool overwrite,
        Guid? requestedTransferId,
        string? baseSha256,
        Actor actor,
        CancellationToken cancellationToken,
        Func<ServerFileTransfer, Task>? onCompleted = null)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureNotReadOnly(server);

        var normalized = ServerPathPolicy.RequireWritablePath(path);

        using var lease = await limiter.AcquireTransferAsync(serverId, cancellationToken);
        var transfer = await CreateTransferAsync(serverId, normalized, requestedTransferId, actor, cancellationToken);

        var transferId = transfer.Id.ToString("N");
        var chunkSize = Math.Clamp(options.Value.FileChunkBytes, 16 * 1024, BulkStream.MaxPayloadBytes);
        var maxBytes = Math.Max(options.Value.MaxUploadBytes, chunkSize);
        long total = 0;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        var responseTimeout = TimeSpan.FromSeconds(
            Math.Clamp(options.Value.TransferPendingTimeoutSeconds, 60, 86400 * 7));

        BulkStream? stream = null;
        Task<AgentMessage>? responseTask = null;
        var agentErrorCode = string.Empty;

        try
        {
            // 先登记响应再发送：代理在元数据阶段就能拒绝（例如目标已存在），面板应立即停止传输。
            responseTask = hub.WaitForResponseAsync(
                serverId,
                transferId,
                responseTimeout,
                cancellationToken);

            stream = await hub.OpenBulkStreamAsync(
                serverId,
                transferId,
                BulkStreamTypes.Upload,
                new ServerMessage
                {
                    FileUploadChunk = new FileUploadChunk
                    {
                        TransferId = transferId,
                        Sequence = 0,
                        Eof = false,
                        Path = normalized,
                        Overwrite = overwrite,
                        BaseSha256 = baseSha256 ?? string.Empty,
                    },
                },
                cancellationToken);

            var earlyResponse = false;

            while (!earlyResponse)
            {
                if (stream.Completion.IsFaulted)
                {
                    await stream.Completion;
                }

                var read = await body.ReadAsync(cancellationToken);
                var buffer = read.Buffer;
                var consumedOffset = 0L;

                try
                {
                    var position = buffer.Start;

                    while (buffer.TryGet(ref position, out var memory))
                    {
                        var offset = 0;

                        while (offset < memory.Length)
                        {
                            if (responseTask.IsCompleted)
                            {
                                earlyResponse = true;
                                break;
                            }

                            var take = Math.Min(chunkSize, memory.Length - offset);
                            total += take;

                            if (total > maxBytes)
                            {
                                await stream.SendErrorAsync(
                                    "file_too_large",
                                    "上传文件超过服务器允许的大小。",
                                    CancellationToken.None);

                                throw new BusinessErrorException(
                                    413,
                                    "file_too_large",
                                    "上传文件超过服务器允许的大小。");
                            }

                            hash.AppendData(memory.Span.Slice(offset, take));
                            await stream.SendDataAsync(memory.Slice(offset, take), cancellationToken);
                            offset += take;
                        }

                        if (earlyResponse)
                        {
                            break;
                        }

                        consumedOffset += memory.Length;
                    }
                }
                finally
                {
                    // Kestrel 的 HTTP/1 消息体只接受由本序列 GetPosition 生成的偏移位置。
                    body.AdvanceTo(buffer.GetPosition(consumedOffset), buffer.End);
                }

                if (read.IsCompleted)
                {
                    break;
                }
            }

            var sha256 = Hex(hash.GetHashAndReset());
            AgentMessage response;

            if (earlyResponse)
            {
                // 代理已提前拒绝；不再发送剩余数据，并通知代理回收该传输。
                try
                {
                    await stream.SendErrorAsync("cancelled", "面板已中止上传。", CancellationToken.None);
                }
                catch (Exception)
                {
                    // 通道可能已断开，收尾以代理控制流上的结果为准。
                }

                response = await responseTask;
                sha256 = string.Empty;
            }
            else
            {
                await stream.SendEndAsync(sha256, (ulong)total, cancellationToken);
                response = await AwaitUploadResultAsync(responseTask, stream);
            }

            if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileOp)
            {
                throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的上传结果。");
            }

            transfer.Status = response.FileOp.Success
                ? ServerFileTransferStatuses.Succeeded
                : ServerFileTransferStatuses.Failed;
            agentErrorCode = response.FileOp.ErrorCode;
            transfer.SizeBytes = total;
            transfer.Sha256 = string.IsNullOrEmpty(sha256) ? null : sha256;
            transfer.CompletedAt = clock.UtcNow;
            transfer.Error = string.IsNullOrWhiteSpace(response.FileOp.Error)
                ? null
                : response.FileOp.Error;

            await CompleteAsync(
                transfer,
                transfer.Status == ServerFileTransferStatuses.Succeeded
                    ? "server.file.upload"
                    : "server.file.upload_failed",
                actor,
                normalized,
                total,
                sha256,
                CancellationToken.None,
                onCompleted);
        }
        catch (Exception ex)
        {
            transfer.Status = ServerFileTransferStatuses.Failed;
            transfer.SizeBytes = total;
            transfer.CompletedAt = clock.UtcNow;
            transfer.Error = ex.Message;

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
                    JsonSerializer.Serialize(new { transfer.Id, path = normalized, total, error = ex.Message }),
                    actor.IpAddress,
                    CancellationToken.None);
            }
            catch (Exception auditError)
            {
                logger.LogWarning(auditError, "记录上传失败审计时出错。");
            }

            if (stream is not null)
            {
                try
                {
                    await stream.SendErrorAsync("cancelled", ex.Message, CancellationToken.None);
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

            throw;
        }
        finally
        {
            // 提前失败或建立流失败时，挂起项不能留到响应超时，否则同 Id 重试会 409。
            hub.RemovePending(serverId, transferId);

            if (stream is not null)
            {
                hub.CloseStream(serverId, transferId, stream);
            }
        }

        // 代理已明确拒绝：优先按结构化错误码映射，供界面弹出覆盖确认。
        if (transfer.Status == ServerFileTransferStatuses.Failed)
        {
            var error = transfer.Error ?? "上传失败。";

            if (!string.IsNullOrWhiteSpace(agentErrorCode))
            {
                throw BulkErrorMapper.ToException(agentErrorCode, error);
            }

            if (error.Contains("已存在", StringComparison.Ordinal))
            {
                throw BusinessErrorException.Conflict(
                    "file_exists",
                    "目标文件已存在，如需覆盖请使用覆盖上传。");
            }

            throw new BusinessErrorException(502, "agent_file_error", error);
        }

        return ToResponse(transfer);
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
            cancellationToken);

        // 调用方补充的审计（如在线编辑）与上传台账落在同一事务。
        if (onCompleted is not null)
        {
            await onCompleted(transfer);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
