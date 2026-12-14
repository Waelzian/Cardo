using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Cardo.GatewayControl.Infrastructure;

public sealed record Actor(Guid? Id, string? Name, string? IpAddress);

/// <summary>从当前请求提取审计操作者。后台任务使用系统身份，不经过这里。</summary>
public static class ActorContext
{
    public static Actor From(HttpContext context)
    {
        var idValue = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return new Actor(
            Guid.TryParse(idValue, out var id) ? id : null,
            context.User.Identity?.Name,
            context.Connection.RemoteIpAddress?.ToString());
    }
}
