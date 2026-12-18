using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerFileDownloadService
{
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
            cancellationToken,
            result: verified ? "success" : "failure");

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>中断路径只记录一次失败台账与审计；单个数据库/审计异常不覆盖原始错误。</summary>
    private async Task RecordDownloadFailureAsync(
        Guid serverId,
        ServerFileTransfer transfer,
        Actor actor,
        string path,
        long total,
        string error)
    {
        transfer.Status = ServerFileTransferStatuses.Failed;
        transfer.SizeBytes = total;
        transfer.CompletedAt = clock.UtcNow;
        transfer.Error = error;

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
                JsonSerializer.Serialize(new { transfer.Id, path, total, error }),
                actor.IpAddress,
                CancellationToken.None,
                result: "failure");
        }
        catch (Exception auditError)
        {
            logger.LogWarning(auditError, "记录下载失败审计时出错。");
        }
    }

    private static void ApplyHeaders(Microsoft.AspNetCore.Http.HttpResponse response, string path, long? contentLength)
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
