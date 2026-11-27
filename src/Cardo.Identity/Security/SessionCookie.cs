using Cardo.Shared;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Security;

/// <summary>
/// 会话 Cookie 只保存不可猜测的 sid，真实状态在 identity.sessions。
/// 放在 IdP/Security，供协议端点、宿主与管理面共用。
/// </summary>
public static class SessionCookie
{
    public static void Write(HttpContext context, Guid sid, DateTimeOffset expiresAt)
        => context.Response.Cookies.Append(CardoDefaults.CookieName, sid.ToString("D"), CreateOptions(context, expiresAt));

    public static void Clear(HttpContext context)
        => context.Response.Cookies.Delete(CardoDefaults.CookieName, CreateOptions(context, null));

    public static Guid? Read(HttpContext context)
        => Guid.TryParse(context.Request.Cookies[CardoDefaults.CookieName], out var sid) ? sid : null;

    private static CookieOptions CreateOptions(HttpContext context, DateTimeOffset? expiresAt)
        => new()
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            // 固定 Secure：非 localhost 必须走 HTTPS；localhost 允许浏览器接收 Secure Cookie。
            Secure = true,
            Path = "/",
            IsEssential = true,
            Expires = expiresAt,
        };
}
