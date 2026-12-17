using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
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
