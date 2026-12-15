using System.Security.Claims;
using System.Text.Json;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

public static partial class PanelAuthEndpoints
{
    private static readonly TimeSpan StateCookieLifetime = TimeSpan.FromMinutes(10);

    private static string SafeReturnUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || !value.StartsWith('/')
            || value.StartsWith("//")
            || value.StartsWith("/\\"))
        {
            return "/";
        }

        return value;
    }

    private static void SetPanelCookie(HttpContext context, string sid, double maxAgeHours)
    {
        context.Response.Cookies.Append(
            CardoDefaults.PanelCookieName,
            sid,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                MaxAge = TimeSpan.FromHours(Math.Max(0.05, maxAgeHours)),
                IsEssential = true,
            });
    }

    private static void ClearPanelCookie(HttpContext context)
        => context.Response.Cookies.Delete(
            CardoDefaults.PanelCookieName,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
            });

    private static void SetStateCookie(HttpContext context, string value)
        => context.Response.Cookies.Append(
            CardoDefaults.PanelOidcStateCookieName,
            value,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/auth",
                MaxAge = StateCookieLifetime,
                IsEssential = true,
            });

    private static void ClearStateCookie(HttpContext context)
        => context.Response.Cookies.Delete(
            CardoDefaults.PanelOidcStateCookieName,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/auth",
            });
}
