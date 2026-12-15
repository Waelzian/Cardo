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

    /// <summary>文件能力必须显式开启；未开启时面板与代理都拒绝访问。</summary>
    public static void EnsureFilesEnabled(ServerNode server)
    {
        if (!server.FilesEnabled)
        {
            throw new BusinessErrorException(403, "files_disabled", "服务器未开启文件管理能力。");
        }

        if (server.Status != ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止文件操作。");
        }
    }

    public static void EnsureNotReadOnly(ServerNode server)
    {
        if (server.ReadOnly)
        {
            throw new BusinessErrorException(409, "server_read_only", "服务器处于只读模式，禁止文件写操作。");
        }

        EnsureFilesEnabled(server);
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

    /// <summary>代理错误码到 HTTP 语义的统一映射；批量与单文件操作共用。</summary>
    public static BusinessErrorException MapFileError(string? code, string message)
        => code switch
        {
            "path_not_allowed" => BusinessErrorException.Forbidden("path_not_allowed", message),
            "files_disabled" => BusinessErrorException.Forbidden("files_disabled", message),
            "read_only" => BusinessErrorException.Conflict("read_only", message),
            "not_found" => BusinessErrorException.NotFound("文件"),
            "invalid_request" => BusinessErrorException.Invalid("invalid_request", message),
            "file_conflict" => BusinessErrorException.Conflict("file_conflict", message),
            "file_exists" => BusinessErrorException.Conflict("file_exists", message),
            "batch_partial" => BusinessErrorException.Conflict("batch_partial", message),
            "not_supported" => new BusinessErrorException(501, "not_supported", message),
            "quota_exceeded" => new BusinessErrorException(429, "quota_exceeded", message),
            "bulk_unavailable" => new BusinessErrorException(409, "bulk_unavailable", message),
            "timeout" => new BusinessErrorException(504, "agent_timeout", message),
            "cancelled" => new BusinessErrorException(409, "cancelled", message),
            _ => new BusinessErrorException(502, "agent_file_error", message),
        };
}
