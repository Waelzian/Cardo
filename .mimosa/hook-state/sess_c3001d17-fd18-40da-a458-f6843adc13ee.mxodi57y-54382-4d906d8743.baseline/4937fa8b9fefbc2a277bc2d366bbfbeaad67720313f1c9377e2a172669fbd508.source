using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Cardo.Observability.Infrastructure;

/// <summary>审计查询的操作者；后台任务使用系统身份。</summary>
public sealed record AuditActor(Guid? Id, string? Name, string? IpAddress)
{
    public static AuditActor System { get; } = new(null, "system", null);
}

public static class AuditActorContext
{
    public static AuditActor From(HttpContext context)
    {
        var idValue = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        return new AuditActor(
            Guid.TryParse(idValue, out var id) ? id : null,
            context.User.Identity?.Name,
            context.Connection.RemoteIpAddress?.ToString());
    }
}
