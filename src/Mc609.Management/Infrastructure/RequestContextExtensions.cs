using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Mc609.Management.Infrastructure;

public static class RequestContextExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal principal)
        => Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static Guid? GetSessionId(this ClaimsPrincipal principal)
        => Guid.TryParse(principal.FindFirstValue(Mc609.Shared.Mc609Defaults.SessionIdClaim), out var id) ? id : null;

    /// <summary>调用方 IP。当前直接取连接地址，阶段 9 接入 Caddy 后再启用转发头。</summary>
    public static string? GetClientIp(this HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString();

    public static string? GetUserAgent(this HttpContext context)
        => context.Request.Headers.UserAgent.ToString();
}
