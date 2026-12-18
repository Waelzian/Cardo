using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>把 Agent 的结构化错误码映射为面板业务错误；未知码一律按代理错误处理。</summary>
public static class BulkErrorMapper
{
    public static BusinessErrorException ToException(string? code, string? message)
    {
        var text = string.IsNullOrWhiteSpace(message) ? "服务器代理返回错误。" : message;

        return (code ?? string.Empty).ToLowerInvariant() switch
        {
            "path_not_allowed" => BusinessErrorException.Forbidden("path_not_allowed", text),
            "files_disabled" => BusinessErrorException.Forbidden("files_disabled", text),
            "terminal_disabled" => BusinessErrorException.Forbidden("terminal_disabled", text),
            "not_found" => new BusinessErrorException(404, "not_found", text),
            "invalid_request" => BusinessErrorException.Invalid("invalid_request", text),
            "not_supported" => new BusinessErrorException(501, "not_supported", text),
            "file_exists" => BusinessErrorException.Conflict("file_exists", text),
            "file_conflict" => BusinessErrorException.Conflict("file_conflict", text),
            "batch_partial" => BusinessErrorException.Conflict("batch_partial", text),
            "read_only" => new BusinessErrorException(409, "server_read_only", text),
            "bulk_unavailable" => new BusinessErrorException(409, "agent_bulk_unavailable", text),
            "quota_exceeded" => new BusinessErrorException(429, "quota_exceeded", text),
            "cancelled" => new BusinessErrorException(409, "cancelled", text),
            "file_too_large" => new BusinessErrorException(413, "file_too_large", text),
            "timeout" => new BusinessErrorException(504, "agent_timeout", text),
            "credit_exceeded" => new BusinessErrorException(502, "agent_protocol_error", text),
            _ => new BusinessErrorException(502, "agent_file_error", text),
        };
    }
}
