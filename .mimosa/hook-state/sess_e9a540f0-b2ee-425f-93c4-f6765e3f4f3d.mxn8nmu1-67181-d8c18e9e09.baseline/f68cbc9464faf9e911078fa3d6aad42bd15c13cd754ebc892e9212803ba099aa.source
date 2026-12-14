using System.Security.Cryptography;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 流式分块下载：每块直接写入响应的 <see cref="PipeWriter"/>，形成端到端背压；
/// 首块携带文件总长并设置 <c>Content-Length</c>，校验失败时中断连接而不是返回 200 + 截断内容。
/// </summary>
public sealed class ServerFileDownloadService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    ServerConcurrencyLimiter limiter,
    AuditEventWriter audit,
    IClock clock,
    IOptions<ServerRecordingOptions> options,
    ILogger<ServerFileDownloadService> logger)
{
    public async Task DownloadAsync(
        Guid serverId,
        string? path,
        HttpContext context,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureFilesEnabled(server);

        var normalized = ServerPathPolicy.Normalize(path);

        if (context.Response.SupportsTrailers())
        {
            context.Response.DeclareTrailer("X-File-Sha256");
        }

        using var lease = await limiter.AcquireTransferAsync(serverId, cancellationToken);

        var transfer = new ServerFileTransfer
        {
            Id = Guid.CreateVersion7(),
            ServerId = serverId,
            Direction = ServerFileTransferDirections.Download,
            Path = normalized,
            Status = ServerFileTransferStatuses.Pending,
            RequestedByUserId = actor.Id,
            RequestedByName = ServerCommandSupport.Trim(actor.Name, 128),
            StartedAt = clock.UtcNow,
        };

        db.ServerFileTransfers.Add(transfer);
        await db.SaveChangesAsync(cancellationToken);

        var transferId = transfer.Id.ToString("N");
        var chunkSize = Math.Clamp(options.Value.FileChunkBytes, 16 * 1024, BulkStream.MaxPayloadBytes);
        var stream = await hub.OpenBulkStreamAsync(
            serverId,
            transferId,
            BulkStreamTypes.Download,
            new ServerMessage
            {
                FileDownloadRequest = new FileDownloadRequest
                {
                    TransferId = transferId,
                    Path = normalized,
                    ChunkSize = chunkSize,
                },
            },
            cancellationToken);

        var started = false;
        var completed = false;
        var abortReason = "user_cancelled";
        var failure = (string?)null;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        var agentSha = (string?)null;
        long agentTotal = -1;

        // 代理槽位满/断流时可能不发任何帧；空闲超时保证请求不会永久悬挂。
        var idleTimeout = TimeSpan.FromSeconds(
            Math.Clamp(options.Value.StreamIdleTimeoutSeconds, 5, 600));
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idle.CancelAfter(idleTimeout);

        try
        {
            await foreach (var chunk in stream.ReadAsync(idle.Token))
            {
                idle.CancelAfter(idleTimeout);

                if (chunk.Kind == BulkEventKind.Error)
                {
                    completed = true;
                    throw BulkErrorMapper.ToException(chunk.ErrorCode, chunk.ErrorMessage);
                }

                if (!started)
                {
                    // 首帧携带代理打开文件时的大小提示；空文件由 END 帧给出。
                    // 若源文件在传输中变化，END 的长度校验会失败并中断响应。
                    var contentLength = chunk.Kind == BulkEventKind.End
                        ? (long)chunk.TotalBytes
                        : chunk.TotalBytes > 0
                            ? (long)chunk.TotalBytes
                            : (long?)null;
                    ApplyHeaders(context.Response, normalized, contentLength);
                    started = true;
                }

                if (chunk.Kind == BulkEventKind.Data && chunk.Data.Length > 0)
                {
                    await context.Response.BodyWriter.WriteAsync(chunk.Data, cancellationToken);
                    await context.Response.BodyWriter.FlushAsync(cancellationToken);
                    hash.AppendData(chunk.Data.Span);
                    total += chunk.Data.Length;
                }

                if (chunk.Kind == BulkEventKind.End)
                {
                    agentSha = chunk.Sha256;
                    agentTotal = (long)chunk.TotalBytes;
                    completed = true;
                    break;
                }
            }

            var computed = Hex(hash.GetHashAndReset());
            var verified = agentTotal >= 0
                           && agentTotal == total
                           && !string.IsNullOrEmpty(agentSha)
                           && string.Equals(agentSha, computed, StringComparison.OrdinalIgnoreCase);

            if (!verified)
            {
                failure = "下载内容 SHA-256 或总长度与代理声明不一致。";
            }

            transfer.SizeBytes = total;
            transfer.Sha256 = computed;
            transfer.Status = verified
                ? ServerFileTransferStatuses.Succeeded
                : ServerFileTransferStatuses.Failed;
            transfer.CompletedAt = clock.UtcNow;
            transfer.Error = failure;

            await CompleteAsync(transfer, verified, actor, normalized, total, computed, failure);

            // 流式响应无法在开头知道哈希；支持 trailer 的客户端可在结束后读取。
            if (context.Response.SupportsTrailers())
            {
                context.Response.AppendTrailer("X-File-Sha256", computed);
            }

            if (!verified && started)
            {
                logger.LogWarning("下载 {Path} 校验失败，已中断响应。", normalized);
                context.Abort();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            abortReason = "timeout";
            throw new BusinessErrorException(504, "agent_timeout", "等待代理文件数据超时。");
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
                logger.LogWarning(saveError, "记录下载失败状态时出错。");
            }

            try
            {
                await audit.WriteAsync(
                    "server.file.download_failed",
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
                logger.LogWarning(auditError, "记录下载失败审计时出错。");
            }

            if (started)
            {
                logger.LogWarning(ex, "下载 {Path} 中断，已终止响应。", normalized);
                context.Abort();
                return;
            }

            throw;
        }
        finally
        {
            // 客户端断开、空闲超时或异常中止时通知代理停止读取，避免代理继续占用下载槽位。
            if (!completed)
            {
                hub.TrySend(serverId, new ServerMessage
                {
                    CancelRequest = new CancelRequest
                    {
                        RequestId = transferId,
                        Reason = abortReason,
                    },
                });
            }

            hub.CloseStream(serverId, transferId, stream);
        }
    }

    private async Task CompleteAsync(
        ServerFileTransfer transfer,
        bool verified,
        Actor actor,
        string path,
        long total,
        string sha256,
        string? failure,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            verified ? "server.file.download" : "server.file.download_failed",
            actor.Id,
            actor.Name,
            "server",
            transfer.ServerId.ToString(),
            JsonSerializer.Serialize(new { transfer.Id, path, total, sha256, failure }),
            actor.IpAddress,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private static void ApplyHeaders(HttpResponse response, string path, long? contentLength)
    {
        var name = FileName(path);
        var ascii = new string(name.Select(c => c is >= (char)32 and < (char)127 && c != '"' ? c : '_').ToArray());

        response.ContentType = "application/octet-stream";

        if (contentLength is { } length)
        {
            response.ContentLength = length;
        }

        response.Headers.ContentDisposition =
            $"attachment; filename=\"{ascii}\"; filename*=UTF-8''{Uri.EscapeDataString(name)}";
    }
}
