using System.Security.Claims;
using System.Text.Encodings.Web;
using Cardo.Shared;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 面板会话认证：Cookie 只携带随机 sid，服务端会话行持有加密令牌。
/// IdP 不可用时抛 503 业务错误，不清 Cookie；会话失效才清 Cookie 并 401。
/// </summary>
public sealed class PanelAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    PanelSessionService sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // 文档路由与公开接口不触发面板会话校验：IdP 故障时仍要能加载 SPA 与初始化页。
        var path = Context.Request.Path;
        if (!path.StartsWithSegments("/api")
            || path.StartsWithSegments("/api/setup")
            || path.StartsWithSegments("/api/public"))
        {
            return AuthenticateResult.NoResult();
        }

        var sid = Context.Request.Cookies[CardoDefaults.PanelCookieName];
        if (string.IsNullOrWhiteSpace(sid))
        {
            return AuthenticateResult.NoResult();
        }

        var context = await sessions.ValidateAsync(sid, Context.RequestAborted);
        if (context is null)
        {
            ClearCookie();
            return AuthenticateResult.Fail("session_invalid");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, context.UserId.ToString()),
            new(ClaimTypes.Name, context.UserName),
            new("display_name", context.DisplayName),
            new(CardoDefaults.SessionIdClaim, context.Sid),
            new(CardoDefaults.AuthMethodClaim, context.BreakGlass ? "break_glass" : "oidc"),
            new(CardoDefaults.AuthTimeClaim, context.AuthTime.ToUnixTimeSeconds().ToString()),
        };

        if (!string.IsNullOrWhiteSpace(context.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, context.Email));
        }

        if (context.ElevatedAt is { } elevatedAt)
        {
            claims.Add(new Claim(CardoDefaults.ElevatedAtClaim, elevatedAt.ToUnixTimeSeconds().ToString()));
        }

        if (!string.IsNullOrWhiteSpace(context.ElevatedMethod))
        {
            claims.Add(new Claim(CardoDefaults.ElevatedMethodClaim, context.ElevatedMethod));
        }

        claims.Add(new Claim(CardoDefaults.StepUpWindowClaim, context.StepUpWindowSeconds.ToString()));

        if (context.MfaAvailable)
        {
            claims.Add(new Claim(CardoDefaults.MfaAvailableClaim, "true"));
        }

        foreach (var strength in context.MfaStrengthMethods)
        {
            claims.Add(new Claim(CardoDefaults.MfaStrengthClaim, strength));
        }

        foreach (var amr in context.Amr)
        {
            claims.Add(new Claim("amr", amr));
        }

        if (context.BreakGlass)
        {
            claims.Add(new Claim(CardoDefaults.PanelBreakGlassClaim, "true"));
        }

        foreach (var permission in context.Permissions)
        {
            claims.Add(new Claim(CardoDefaults.PermissionClaim, permission));
        }

        foreach (var role in context.Roles)
        {
            claims.Add(new Claim(CardoDefaults.RoleClaim, role));
        }

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    private void ClearCookie()
    {
        Response.Cookies.Delete(
            CardoDefaults.PanelCookieName,
            new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Path = "/",
            });
    }
}
