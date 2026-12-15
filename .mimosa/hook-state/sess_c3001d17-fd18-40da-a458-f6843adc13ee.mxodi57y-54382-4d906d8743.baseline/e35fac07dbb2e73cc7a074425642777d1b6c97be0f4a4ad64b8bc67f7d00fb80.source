using Cardo.Identity.Services;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Security;

/// <summary>
/// 登录挑战的浏览器绑定 Cookie，只允许在 MFA 端点读取。
/// 值由挑战 ID 与随机令牌组成；服务端只保存令牌的 SHA-256。
/// </summary>
public static class MfaChallengeCookie
{
    public const string Name = "cardo.mfa-challenge";

    private const string Path = "/api/auth/mfa";

    public static void Write(HttpContext context, Guid challengeId, string token)
        => context.Response.Cookies.Append(
            Name,
            $"{challengeId:N}.{token}",
            CreateOptions(context));

    public static void Clear(HttpContext context)
        => context.Response.Cookies.Delete(Name, CreateOptions(context));

    /// <summary>返回 cookie 中的随机令牌；挑战 ID 不匹配或格式错误时返回 null。</summary>
    public static string? ReadToken(HttpContext context, Guid challengeId)
    {
        var value = context.Request.Cookies[Name];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var separator = value.IndexOf('.');
        if (separator <= 0 || separator == value.Length - 1)
        {
            return null;
        }

        return Guid.TryParseExact(value[..separator], "N", out var id) && id == challengeId
            ? value[(separator + 1)..]
            : null;
    }

    private static CookieOptions CreateOptions(HttpContext context)
        => new()
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = true,
            Path = Path,
            IsEssential = true,
            MaxAge = TimeSpan.FromMinutes(5),
        };
}
