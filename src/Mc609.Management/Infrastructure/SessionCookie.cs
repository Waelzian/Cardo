using Mc609.Shared;
using Microsoft.AspNetCore.Http;

namespace Mc609.Management.Infrastructure;

/// <summary>
/// 会话 Cookie 只保存不可猜测的 sid，真实状态在 identity.sessions。
/// 这样"结束指定会话"才能立即生效，也是阶段 2/4 复用会话模型的前提。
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
            SameSite = SameSiteMode.Strict,
            Secure = context.Request.IsHttps,
            Path = "/",
            IsEssential = true,
            Expires = expiresAt,
        };
}
