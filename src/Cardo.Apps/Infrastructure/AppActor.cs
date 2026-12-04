using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Cardo.Apps.Infrastructure;

/// <summary>应用商店审计操作者。与 ServerControl 的 Actor 解耦，避免模块间共享内部类型。</summary>
public sealed record AppActor(Guid? Id, string? Name, string? IpAddress)
{
    public static AppActor From(HttpContext context)
    {
        var idValue = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return new AppActor(
            Guid.TryParse(idValue, out var id) ? id : null,
            context.User.Identity?.Name,
            context.Connection.RemoteIpAddress?.ToString());
    }
}
