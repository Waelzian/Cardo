using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>主机类代理错误的统一映射；代理返回稳定机器码，面板不解析中文文案。</summary>
internal static class ServerHostSupport
{
    public static BusinessErrorException MapAgentError(string? code, string message)
        => code switch
        {
            "not_supported" => new BusinessErrorException(501, "not_supported", message),
            "not_found" => new BusinessErrorException(404, "not_found", message),
            "files_disabled" => BusinessErrorException.Forbidden("files_disabled", message),
            "path_not_allowed" => BusinessErrorException.Forbidden("path_not_allowed", message),
            "permission_denied" => new BusinessErrorException(403, "permission_denied", message),
            "read_only" => BusinessErrorException.Conflict("read_only", message),
            "server_disabled" => BusinessErrorException.Conflict("server_disabled", message),
            "capability_unavailable" => BusinessErrorException.Conflict("capability_unavailable", message),
            "invalid_request" => BusinessErrorException.Invalid("invalid_request", message),
            "validation_failed" => BusinessErrorException.Invalid("validation_failed", message),
            "quota_exceeded" => new BusinessErrorException(429, "quota_exceeded", message),
            "bulk_unavailable" => new BusinessErrorException(409, "bulk_unavailable", message),
            "timeout" => new BusinessErrorException(504, "agent_timeout", message),
            "cancelled" => new BusinessErrorException(409, "cancelled", message),
            _ => new BusinessErrorException(502, "agent_error", message),
        };
}
