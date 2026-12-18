using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>文件浏览与目录操作：能力开关 + 路径策略 + 代理端符号链接逃逸兜底。</summary>
public sealed partial class ServerFileService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    AuditEventWriter audit,
    IOptions<ServerRecordingOptions> options,
    IClock clock)
{
    public async Task<ServerFileListResponse> ListAsync(
        Guid serverId,
        string? path,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureFilesEnabled(server);

        var normalized = ServerPathPolicy.Normalize(path);
        var requestId = Guid.NewGuid().ToString("N");
        var message = new ServerMessage
        {
            FileListRequest = new FileListRequest { RequestId = requestId, Path = normalized },
        };

        var response = await hub.RequestAsync(serverId, requestId, message, cancellationToken);
        if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileList)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的文件列表。");
        }

        var result = response.FileList;
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            throw MapListError(result.Error);
        }

        if (options.Value.AuditFileBrowsing)
        {
            await audit.WriteAsync(
                "server.file.list",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { path = result.Path, entries = result.Entries.Count }),
                actor.IpAddress,
                cancellationToken);
        }

        return new ServerFileListResponse(
            serverId,
            result.Path,
            result.Entries.Select(entry => new ServerFileEntryResponse(
                entry.Name,
                entry.Path,
                entry.IsDirectory,
                entry.Size,
                entry.ModifiedAtUnix > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(entry.ModifiedAtUnix)
                    : null,
                entry.Mode)).ToList(),
            result.Truncated);
    }

    /// <summary>读取文本文件内容用于在线编辑；超过 2MB、二进制或非 UTF-8 一律只读。</summary>
    public async Task<ServerFileContentResponse> ReadContentAsync(
        Guid serverId,
        string? path,
        Actor actor,
        CancellationToken cancellationToken)
    {
        const int maxBytes = 2 * 1024 * 1024;

        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureFilesEnabled(server);

        var normalized = ServerPathPolicy.Normalize(path);
        var requestId = Guid.NewGuid().ToString("N");
        var message = new ServerMessage
        {
            FileReadRequest = new FileReadRequest
            {
                RequestId = requestId,
                Path = normalized,
                MaxBytes = maxBytes,
            },
        };

        var response = await hub.RequestAsync(serverId, requestId, message, cancellationToken);
        if (response.PayloadCase != AgentMessage.PayloadOneofCase.FileRead)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的文件读取结果。");
        }

        var result = response.FileRead;
        if (!string.IsNullOrWhiteSpace(result.Error))
        {
            await audit.WriteAsync(
                "server.file.read",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new
                {
                    path = result.Path,
                    errorCode = result.ErrorCode,
                    error = result.Error,
                }),
                actor.IpAddress,
                cancellationToken,
                result: "failure");

            throw MapFileError(result.ErrorCode, result.Error);
        }

        var readOnly = result.Truncated || result.Binary
                       || result.Encoding is "non-utf8" or "binary";
        string? content = null;

        if (!readOnly)
        {
            try
            {
                var data = result.Data.ToByteArray();
                var offset = result.HasBom && data.Length >= 3 ? 3 : 0;
                content = new UTF8Encoding(false, true).GetString(data, offset, data.Length - offset);
            }
            catch (DecoderFallbackException)
            {
                readOnly = true;
            }
        }

        await audit.WriteAsync(
            "server.file.read",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { path = result.Path, size = result.Size, result.Truncated }),
            actor.IpAddress,
            cancellationToken);

        return new ServerFileContentResponse(
            result.Path,
            content,
            string.IsNullOrWhiteSpace(result.Sha256) ? null : result.Sha256,
            result.Size,
            result.Truncated,
            readOnly,
            result.Encoding,
            result.HasBom,
            result.Crlf);
    }

    private static BusinessErrorException MapListError(string error)
    {
        // FileListResult 没有独立错误码字段，代理用 "code: message" 前缀传递可映射码。
        var separator = error.IndexOf(':');
        if (separator > 0
            && error[..separator] is "quota_exceeded" or "read_only" or "files_disabled"
                or "path_not_allowed" or "not_found" or "invalid_request" or "not_supported"
                or "timeout" or "cancelled")
        {
            var code = error[..separator];
            var message = error[(separator + 1)..].Trim();

            return code switch
            {
                "quota_exceeded" => new BusinessErrorException(429, "quota_exceeded", message),
                "read_only" => BusinessErrorException.Conflict("read_only", message),
                "files_disabled" => BusinessErrorException.Forbidden("files_disabled", message),
                "path_not_allowed" => BusinessErrorException.Forbidden("path_not_allowed", message),
                "not_found" => new BusinessErrorException(404, "not_found", message),
                "invalid_request" => BusinessErrorException.Invalid("invalid_request", message),
                "not_supported" => new BusinessErrorException(501, "not_supported", message),
                "timeout" => new BusinessErrorException(504, "agent_timeout", message),
                _ => new BusinessErrorException(409, "cancelled", message),
            };
        }

        return new BusinessErrorException(502, "agent_file_error", error);
    }
}
