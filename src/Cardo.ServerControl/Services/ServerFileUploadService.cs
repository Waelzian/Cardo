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
public sealed partial class ServerFileUploadService(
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

        var configuredTimeout = TimeSpan.FromSeconds(
            Math.Clamp(options.Value.TransferPendingTimeoutSeconds, 60, 86400 * 7));
        // 上传耗时与客户端带宽/文件大小线性相关，不能沿用 30 分钟总时限；
        // 至少给 24 小时，实际仍受请求取消与数据通道故障约束。
        var responseTimeout = configuredTimeout > TimeSpan.FromHours(24)
            ? configuredTimeout
            : TimeSpan.FromHours(24);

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

            // 代理提前拒绝/断开时，取消正在等待客户端请求体的 ReadAsync，避免慢客户端卡住收尾。
            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _ = responseTask.ContinueWith(
                _ =>
                {
                    try
                    {
                        readCts.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                        // 上传流程已退出并释放取消源。
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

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

                if (responseTask.IsCompleted)
                {
                    earlyResponse = true;
                    break;
                }

                ReadResult read;
                try
                {
                    read = await body.ReadAsync(readCts.Token);
                }
                catch (OperationCanceledException) when (
                    responseTask.IsCompleted && !cancellationToken.IsCancellationRequested)
                {
                    earlyResponse = true;
                    break;
                }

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
            await RecordUploadFailureAsync(
                serverId,
                transfer,
                stream,
                responseTask,
                normalized,
                total,
                actor,
                ex);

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

}
