using System.Security.Cryptography;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Google.Protobuf;
using Microsoft.Extensions.Options;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>流式分块上传：服务端边读边算 SHA-256，代理端校验后落盘。</summary>
public sealed class ServerFileUploadService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit,
    IClock clock,
    IOptions<ServerRecordingOptions> options)
{
    public async Task<ServerFileTransferResponse> UploadAsync(
        Guid serverId,
        string? path,
        Stream body,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureNotReadOnly(server);

        var normalized = ServerPathPolicy.RequireWritablePath(path, ReadRoots(server));

        var transfer = new ServerFileTransfer
        {
            Id = Guid.CreateVersion7(),
            ServerId = serverId,
            Direction = ServerFileTransferDirections.Upload,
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
        var maxBytes = Math.Max(options.Value.MaxUploadBytes, chunkSize);
        var buffer = new byte[chunkSize];
        var sequence = 0;
        long total = 0;

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        try
        {
            while (true)
            {
                var read = await body.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                total += read;
                if (total > maxBytes)
                {
                    throw new BusinessErrorException(413, "file_too_large", "上传文件超过服务器允许的大小。");
                }

                hash.AppendData(buffer, 0, read);
                SendChunk(serverId, transferId, sequence++, buffer, read, normalized, null, false);
            }

            var sha256 = Hex(hash.GetHashAndReset());
            var final = new ServerMessage
            {
                FileUploadChunk = new FileUploadChunk
                {
                    TransferId = transferId,
                    Sequence = sequence,
                    Eof = true,
                    Path = normalized,
                    ExpectedSha256 = sha256,
                },
            };

            var response = await hub.RequestAsync(serverId, transferId, final, cancellationToken);
            if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileOp)
            {
                throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的上传结果。");
            }

            transfer.Status = response.FileOp.Success
                ? ServerFileTransferStatuses.Succeeded
                : ServerFileTransferStatuses.Failed;
            transfer.SizeBytes = total;
            transfer.Sha256 = sha256;
            transfer.CompletedAt = clock.UtcNow;
            transfer.Error = string.IsNullOrWhiteSpace(response.FileOp.Error)
                ? null
                : response.FileOp.Error;
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.file.upload",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { transfer.Id, normalized, total, sha256, transfer.Status }),
                actor.IpAddress,
                cancellationToken);

            return ToResponse(transfer);
        }
        catch (Exception ex)
        {
            transfer.Status = ServerFileTransferStatuses.Failed;
            transfer.SizeBytes = total;
            transfer.CompletedAt = clock.UtcNow;
            transfer.Error = ex.Message;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    private void SendChunk(
        Guid serverId,
        string transferId,
        int sequence,
        byte[] buffer,
        int length,
        string path,
        string? expectedSha256,
        bool eof)
    {
        var message = new ServerMessage
        {
            FileUploadChunk = new FileUploadChunk
            {
                TransferId = transferId,
                Sequence = sequence,
                Data = ByteString.CopyFrom(buffer.AsSpan(0, length).ToArray()),
                Eof = eof,
                Path = path,
                ExpectedSha256 = expectedSha256 ?? string.Empty,
            },
        };

        if (!hub.Send(serverId, message))
        {
            throw new BusinessErrorException(409, "agent_offline", "服务器代理连接已断开。");
        }
    }
}
