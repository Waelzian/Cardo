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

/// <summary>流式分块下载：边转发边校验代理返回的 SHA-256 与总长度。</summary>
public sealed class ServerFileDownloadService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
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
        var normalized = ServerPathPolicy.Normalize(path);
        ServerPathPolicy.EnsureReadable(normalized, ReadRoots(server));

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
        var chunkSize = Math.Clamp(options.Value.FileChunkBytes, 16 * 1024, 1024 * 1024);
        var stream = hub.OpenStream(serverId, transferId, new ServerMessage
        {
            FileDownloadRequest = new FileDownloadRequest
            {
                TransferId = transferId,
                Path = normalized,
                ChunkSize = chunkSize,
            },
        });

        var started = false;
        var failure = (string?)null;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        var agentSha = (string?)null;
        long agentTotal = -1;

        try
        {
            await foreach (var message in stream.Reader.ReadAllAsync(cancellationToken))
            {
                if (message.PayloadCase != AgentMessage.PayloadOneofCase.FileChunk)
                {
                    continue;
                }

                var chunk = message.FileChunk;
                if (!string.IsNullOrWhiteSpace(chunk.Error))
                {
                    throw new BusinessErrorException(502, "agent_file_error", chunk.Error);
                }

                if (chunk.Data.Length > 0)
                {
                    if (!started)
                    {
                        ApplyHeaders(context.Response, normalized);
                        started = true;
                    }

                    await context.Response.Body.WriteAsync(chunk.Data.Memory, cancellationToken);
                    hash.AppendData(chunk.Data.Span);
                    total += chunk.Data.Length;
                }

                if (chunk.Eof)
                {
                    if (!started)
                    {
                        ApplyHeaders(context.Response, normalized);
                        started = true;
                    }

                    agentSha = chunk.Sha256;
                    agentTotal = chunk.TotalBytes;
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
            await db.SaveChangesAsync(CancellationToken.None);

            await audit.WriteAsync(
                verified ? "server.file.download" : "server.file.download_failed",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { transfer.Id, normalized, total, computed, failure }),
                actor.IpAddress,
                CancellationToken.None);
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

    private static void ApplyHeaders(HttpResponse response, string path)
    {
        var name = FileName(path);
        var ascii = new string(name.Select(c => c is >= (char)32 and < (char)127 && c != '"' ? c : '_').ToArray());

        response.ContentType = "application/octet-stream";
        response.Headers.ContentDisposition =
            $"attachment; filename=\"{ascii}\"; filename*=UTF-8''{Uri.EscapeDataString(name)}";
    }
}
