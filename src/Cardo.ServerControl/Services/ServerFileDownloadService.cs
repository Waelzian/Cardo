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
        var failure = (string?)null;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        var agentSha = (string?)null;
        long agentTotal = -1;

        try
        {
            await foreach (var chunk in stream.ReadAsync(cancellationToken))
            {
                if (chunk.Kind == BulkEventKind.Error)
                {
                    throw BulkErrorMapper.ToException(chunk.ErrorCode, chunk.ErrorMessage);
                }

                if (!started)
                {
                    // 首帧或 END 携带文件总长提示，用于提前设置 Content-Length。
                    var contentLength = chunk.Kind == BulkEventKind.End
                        ? (long)chunk.TotalBytes
                        : chunk.TotalBytes > 0 ? (long)chunk.TotalBytes : (long?)null;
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
