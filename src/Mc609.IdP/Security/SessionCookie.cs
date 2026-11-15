using Mc609.Shared;
using Microsoft.AspNetCore.Http;

namespace Mc609.IdP.Security;

/// <summary>
/// 会话 Cookie 只保存不可猜测的 sid，真实状态在 identity.sessions。
/// 放在 IdP/Security，供协议端点、宿主与管理面共用。
/// </summary>
public static class SessionCookie
{
    public static void Write(HttpContext context, Guid sid, DateTimeOffset expiresAt)
        => context.Response.Cookies.Append(Mc609Defaults.CookieName, sid.ToString("D"), CreateOptions(context, expiresAt));

    public static void Clear(HttpContext context)
        => context.Response.Cookies.Delete(Mc609Defaults.CookieName, CreateOptions(context, null));

    public static Guid? Read(HttpContext context)
        => Guid.TryParse(context.Request.Cookies[Mc609Defaults.CookieName], out var sid) ? sid : null;

    private static CookieOptions CreateOptions(HttpContext context, DateTimeOffset? expiresAt)
        => new()
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps,
            Path = "/",
            IsEssential = true,
            Expires = expiresAt,
        };
}
