using System.Security.Claims;
using System.Text.Json;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 面板 BFF 登录入口：OIDC 授权码 + PKCE、回调、退出、break-glass 与当前会话查询。
/// 浏览器不接触 access/refresh/id token，也不直接访问 IdP。
/// </summary>
public static partial class PanelAuthEndpoints
{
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
        ILoggerFactory loggerFactory,
        string? code,
        string? state,
        string? error)
    {
        var logger = loggerFactory.CreateLogger("PanelAuth.Callback");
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

        try
        {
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
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (BusinessErrorException ex)
        {
            logger.LogWarning(
                "面板登录回调失败：code={Code} status={Status}",
                ex.Code,
                ex.StatusCode);
            return Results.Redirect(
                ex.Code == "idp_unavailable"
                    ? "/login?error=idp_unavailable"
                    : "/login?error=idp_login_failed");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "面板登录回调连接身份服务失败。");
            return Results.Redirect("/login?error=idp_unavailable");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "面板登录回调处理失败。");
            return Results.Redirect("/login?error=idp_login_failed");
        }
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
}
