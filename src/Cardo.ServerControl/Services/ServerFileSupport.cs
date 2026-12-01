using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

internal static class ServerFileSupport
{
    public static async Task<ServerNode> RequireServerAsync(
        CardoDbContext db,
        Guid serverId,
        CancellationToken cancellationToken)
        => await db.Servers.FirstOrDefaultAsync(
               x => x.Id == serverId && x.DeletedAt == null,
               cancellationToken)
           ?? throw BusinessErrorException.NotFound("服务器");

    public static IReadOnlyList<string> ReadRoots(ServerNode server)
    {
        if (string.IsNullOrWhiteSpace(server.AllowedRoots))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(server.AllowedRoots) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static void EnsureNotReadOnly(ServerNode server)
    {
        if (server.ReadOnly)
        {
            throw BusinessErrorException.Invalid("server_read_only", "服务器处于只读模式，禁止文件写操作。");
        }

        if (server.Status != ServerStatuses.Active)
        {
            throw BusinessErrorException.Invalid("server_disabled", "服务器已停用，禁止文件操作。");
        }
    }

    public static string Hex(byte[] value) => Convert.ToHexString(value).ToLowerInvariant();

    public static string FileName(string path)
    {
        var normalized = path.Replace('\\', '/').TrimEnd('/');
        var index = normalized.LastIndexOf('/');
        return index < 0 ? normalized : normalized[(index + 1)..];
    }

    public static ServerFileTransferResponse ToResponse(ServerFileTransfer transfer)
        => new(
            transfer.Id,
            transfer.ServerId,
            transfer.Direction,
            transfer.Path,
            transfer.SizeBytes,
            transfer.Sha256,
            transfer.Status,
            transfer.StartedAt,
            transfer.CompletedAt,
            transfer.Error);
}
