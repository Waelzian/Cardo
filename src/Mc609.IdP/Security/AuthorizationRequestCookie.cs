using System.Security.Cryptography;
using System.Text;
using Mc609.Shared;
using Microsoft.AspNetCore.Http;

namespace Mc609.IdP.Security;

/// <summary>
/// 授权请求的浏览器 nonce Cookie。URL 只携带 request_id，
/// 另一个浏览器拿到该 URL 也无法继续，避免 request_id 被转载。
/// </summary>
public static class AuthorizationRequestCookie
{
    public static void Write(HttpContext context, string nonce, DateTimeOffset expiresAt)
        => context.Response.Cookies.Append(
            Mc609Defaults.OidcRequestCookieName,
            nonce,
            CreateOptions(context, expiresAt));

    public static string? Read(HttpContext context)
        => context.Request.Cookies[Mc609Defaults.OidcRequestCookieName];

    public static void Clear(HttpContext context)
        => context.Response.Cookies.Delete(
            Mc609Defaults.OidcRequestCookieName,
            CreateOptions(context, null));

    public static bool Matches(string? cookieNonce, string storedNonce)
    {
        if (string.IsNullOrEmpty(cookieNonce) || string.IsNullOrEmpty(storedNonce))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(cookieNonce),
            Encoding.UTF8.GetBytes(storedNonce));
    }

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
