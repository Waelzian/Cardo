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

/// <summary>
/// 面板 BFF 登录入口：OIDC 授权码 + PKCE、回调、退出、break-glass 与当前会话查询。
/// 浏览器不接触 access/refresh/id token，也不直接访问 IdP。
/// </summary>
public static class PanelAuthEndpoints
{
    private static readonly TimeSpan StateCookieLifetime = TimeSpan.FromMinutes(10);

    public static void MapPanelAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/auth/login", LoginAsync);
        app.MapGet("/auth/callback", CallbackAsync);
        app.MapPost("/auth/logout", LogoutAsync);
        app.MapPost("/auth/break-glass", BreakGlassAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.Login);

        app.MapGet("/api/panel/session", GetSessionAsync)
            .RequireAuthorization(CardoDefaults.AccountSessionPolicy);

        app.MapGet("/api/public/panel-config", GetConfigAsync);
    }

    private static async Task<IResult> LoginAsync(
        HttpContext context,
        PanelOidcClient oidc,
        PanelOidcStateProtector stateProtector,
        PanelSessionService sessions,
        IOptions<PanelOptions> options,
        string? returnUrl,
        bool? stepUp)
    {
        var target = SafeReturnUrl(returnUrl);
        var selectAccount = string.Equals(
            context.Request.Query["switch"].ToString(),
            "1",
            StringComparison.Ordinal);

        // IdP 不可用时先回登录页，让紧急登录仍然可达；也避免会话校验抛出 503。
        if (!await oidc.IsReachableAsync(context.RequestAborted))
        {
            return Results.Redirect(
                $"/login?error=idp_unavailable&returnUrl={Uri.EscapeDataString(target)}");
        }

        if (stepUp != true && !selectAccount)
        {
            var existing = context.Request.Cookies[CardoDefaults.PanelCookieName];
            if (!string.IsNullOrWhiteSpace(existing)
                && await sessions.ValidateAsync(existing, context.RequestAborted) is not null)
            {
                return Results.Redirect(target);
            }
        }

        var state = PanelOidcStateProtector.Create(target, stepUp == true, selectAccount);
        SetStateCookie(context, stateProtector.Protect(state));
        return Results.Redirect(oidc.BuildAuthorizeUrl(state));
    }

    private static async Task<IResult> CallbackAsync(
        HttpContext context,
        PanelOidcClient oidc,
        PanelOidcStateProtector stateProtector,
        PanelSessionService sessions,
        AuditEventWriter audit,
        IOptions<PanelOptions> options,
        string? code,
        string? state,
        string? error)
    {
        var rawState = context.Request.Cookies[CardoDefaults.PanelOidcStateCookieName];
        ClearStateCookie(context);

        var oidcState = string.IsNullOrWhiteSpace(rawState) ? null : stateProtector.Unprotect(rawState);
        if (oidcState is null || !string.Equals(oidcState.State, state, StringComparison.Ordinal))
        {
            return Results.Redirect("/login?error=state_invalid");
        }

        if (!string.IsNullOrWhiteSpace(error))
        {
            return Results.Redirect($"/login?error={Uri.EscapeDataString(error)}");
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return Results.Redirect("/login?error=code_missing");
        }

        var tokens = await oidc.ExchangeCodeAsync(code, oidcState.CodeVerifier, context.RequestAborted);

        if (string.IsNullOrWhiteSpace(tokens.IdToken))
        {
            return Results.Redirect("/login?error=id_token_missing");
        }

        var claims = await oidc.ValidateIdTokenAsync(tokens.IdToken, oidcState.Nonce, context.RequestAborted);
        var previous = context.Request.Cookies[CardoDefaults.PanelCookieName];

        if (!string.IsNullOrWhiteSpace(previous))
        {
            await sessions.RevokeAsync(previous, context.RequestAborted);
        }

        var session = await sessions.CreateFromLoginAsync(tokens, claims, context.RequestAborted);
        SetPanelCookie(context, session.Sid, options.Value.SessionAbsoluteHours);

        await audit.WriteAsync(
            "panel.login",
            session.UserId,
            session.UserName,
            "panel_session",
            session.Sid,
            JsonSerializer.Serialize(new { auth_time = session.AuthTime }),
            context.Connection.RemoteIpAddress?.ToString(),
            context.RequestAborted);

        return Results.Redirect(oidcState.ReturnUrl);
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext context,
        PanelSessionService sessions,
        PanelOidcClient oidc,
        AuditEventWriter audit)
    {
        var sid = context.Request.Cookies[CardoDefaults.PanelCookieName];
        string? idTokenHint = null;

        if (!string.IsNullOrWhiteSpace(sid))
        {
            // 文档路由不触发面板认证，退出审计直接读本地会话，避免丢失操作者。
            var userName = await sessions.GetUserNameAsync(sid, context.RequestAborted);
            idTokenHint = await sessions.GetIdTokenHintAsync(sid, context.RequestAborted);
            await sessions.RevokeAsync(sid, context.RequestAborted);

            await audit.WriteAsync(
                "panel.logout",
                null,
                userName,
                "panel_session",
                sid,
                null,
                context.Connection.RemoteIpAddress?.ToString(),
                context.RequestAborted);
        }

        ClearPanelCookie(context);
        return Results.Ok(new LogoutResponse(oidc.BuildEndSessionUrl(idTokenHint)));
    }

    private static async Task<IResult> BreakGlassAsync(
        BreakGlassLoginRequest request,
        HttpContext context,
        BreakGlassService breakGlass,
        PanelSessionService sessions,
        AuditEventWriter audit,
        IOptions<PanelOptions> options)
    {
        if (!await breakGlass.IsEnabledAsync(context.RequestAborted))
        {
            throw new BusinessErrorException(
                StatusCodes.Status403Forbidden,
                "break_glass_disabled",
                "本地紧急登录未启用。");
        }

        if (!await breakGlass.VerifyAsync(request.Password, context.RequestAborted))
        {
            await audit.WriteAsync(
                "panel.break_glass.failed",
                null,
                "break-glass",
                "panel_session",
                null,
                null,
                context.Connection.RemoteIpAddress?.ToString(),
                context.RequestAborted);

            throw new BusinessErrorException(
                StatusCodes.Status401Unauthorized,
                "invalid_credentials",
                "口令不正确。");
        }

        var session = await sessions.CreateBreakGlassAsync(context.RequestAborted);
        var minutes = Math.Clamp(options.Value.BreakGlassMinutes, 5, 240);
        SetPanelCookie(context, session.Sid, minutes / 60.0);

        await audit.WriteAsync(
            "panel.break_glass.login",
            null,
            "break-glass",
            "panel_session",
            session.Sid,
            null,
            context.Connection.RemoteIpAddress?.ToString(),
            context.RequestAborted);

        return Results.Ok(new BreakGlassLoginResponse(
            session.UserId,
            session.UserName,
            session.DisplayName,
            DateTimeOffset.UtcNow.AddMinutes(minutes)));
    }

    private static async Task<IResult> GetSessionAsync(
        ClaimsPrincipal principal,
        PanelOidcClient oidc,
        IOptions<IdpConnectionOptions> idpOptions,
        PlatformSettingsStore settings)
    {
        var permissions = principal.FindAll(CardoDefaults.PermissionClaim).Select(x => x.Value).ToList();
        var roles = principal.FindAll(CardoDefaults.RoleClaim).Select(x => x.Value).ToList();
        var authTime = ParseEpoch(principal.FindFirst(CardoDefaults.AuthTimeClaim)?.Value);
        var elevatedAt = ParseEpoch(principal.FindFirst(CardoDefaults.ElevatedAtClaim)?.Value);
        var breakGlass = principal.HasClaim(CardoDefaults.PanelBreakGlassClaim, "true");
        var platformName = (await settings.GetAsync(CancellationToken.None)).PlatformName;

        return Results.Ok(new PanelSessionResponse(
            Guid.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)
                ? userId
                : Guid.Empty,
            principal.Identity?.Name ?? string.Empty,
            principal.FindFirst("display_name")?.Value ?? principal.Identity?.Name ?? string.Empty,
            principal.FindFirst(ClaimTypes.Email)?.Value,
            permissions,
            roles,
            authTime,
            elevatedAt,
            breakGlass,
            string.IsNullOrWhiteSpace(platformName) ? oidc.Issuer : idpOptions.Value.NormalizedIssuer()));
    }

    private static async Task<IResult> GetConfigAsync(
        BreakGlassService breakGlass,
        PlatformSettingsStore settings,
        IOptions<IdpConnectionOptions> idpOptions,
        CancellationToken cancellationToken)
    {
        var platformName = (await settings.GetAsync(cancellationToken)).PlatformName;

        return Results.Ok(new PanelConfigResponse(
            idpOptions.Value.NormalizedIssuer(),
            await breakGlass.IsEnabledAsync(cancellationToken),
            string.IsNullOrWhiteSpace(platformName) ? "Cardo" : platformName));
    }

    private static DateTimeOffset ParseEpoch(string? value)
        => long.TryParse(value, out var epoch)
            ? DateTimeOffset.FromUnixTimeSeconds(epoch)
            : DateTimeOffset.UtcNow;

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
