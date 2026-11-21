using System.Security.Claims;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>面板与门户共用的会话入口：密码登录、当前会话、退出。</summary>
public static class SessionEndpoints
{
    public static void MapSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", LoginAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.Login);

        group.MapGet("/me", MeAsync)
            .RequireAuthorization(CardoDefaults.AccountSessionPolicy);

        group.MapPost("/logout", LogoutAsync)
            .RequireAuthorization(CardoDefaults.AccountSessionPolicy);
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        LoginService login,
        SessionViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserName)
            || string.IsNullOrEmpty(request.Password)
            || request.Password.Length > PasswordPolicy.MaxLength)
        {
            return Error(StatusCodes.Status401Unauthorized, "invalid_credentials", "登录名或密码不正确。");
        }

        var outcome = await login.LoginAsync(
            request.UserName,
            request.Password,
            ClientIp(httpContext),
            UserAgent(httpContext),
            cancellationToken);

        switch (outcome.Status)
        {
            case LoginStatus.Success when outcome.User is not null
                                         && outcome.SessionId is not null
                                         && outcome.SessionExpiresAt is not null:
                var sid = Guid.Parse(outcome.SessionId);
                await rotation.CommitLoginAsync(
                    httpContext,
                    sid,
                    outcome.User.Id,
                    outcome.SessionExpiresAt.Value,
                    cancellationToken);

                return Results.Ok(new LoginResponse(
                    "ok",
                    null,
                    null,
                    await views.BuildAsync(outcome.User, cancellationToken)));

            case LoginStatus.MfaRequired when outcome.ChallengeId is not null:
                return Results.Ok(new LoginResponse(
                    "mfa_required",
                    outcome.ChallengeId,
                    outcome.AllowedMethods,
                    null));

            case LoginStatus.MfaEnrollmentRequired when outcome.ChallengeId is not null:
                return Results.Ok(new LoginResponse(
                    "mfa_enrollment_required",
                    outcome.ChallengeId,
                    null,
                    null));

            case LoginStatus.LockedOut:
                return Error(StatusCodes.Status429TooManyRequests, "locked_out", "登录尝试过于频繁，请稍后再试。");

            case LoginStatus.AccountDisabled:
                return Error(StatusCodes.Status403Forbidden, "account_disabled", "账号已停用，请联系管理员。");

            case LoginStatus.AccountPending:
                return Error(StatusCodes.Status403Forbidden, "account_pending", "账号尚未激活，请使用邀请链接完成激活。");

            case LoginStatus.EmailNotVerified:
                return Error(StatusCodes.Status403Forbidden, "email_not_verified", "邮箱尚未验证，请先完成邮箱验证。");

            case LoginStatus.MfaUnavailable:
                return Error(
                    StatusCodes.Status403Forbidden,
                    "mfa_unavailable",
                    "该账号要求多因素认证，但平台没有启用可用的认证方式，请联系管理员。");

            default:
                return Error(StatusCodes.Status401Unauthorized, "invalid_credentials", "登录名或密码不正确。");
        }
    }

    private static async Task<IResult> MeAsync(
        ClaimsPrincipal principal,
        UserService users,
        SessionViewBuilder views,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Results.Unauthorized();
        }

        var user = await users.FindByIdAsync(userId, cancellationToken);
        if (user is null || user.Status != UserStatuses.Active)
        {
            return Results.Unauthorized();
        }

        return Results.Ok(await views.BuildAsync(user, cancellationToken));
    }

    private static async Task<IResult> LogoutAsync(
        ClaimsPrincipal principal,
        AccountSessionService accounts,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(CardoDefaults.SessionIdClaim), out var sid)
            || !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Results.Unauthorized();
        }

        await accounts.LogoutAsync(httpContext, sid, userId, cancellationToken);
        return Results.Ok(new LogoutResponse("ok"));
    }

    private static string? ClientIp(HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString();

    private static string? UserAgent(HttpContext context)
        => context.Request.Headers.UserAgent.ToString() is { Length: > 0 } value ? value : null;

    private static IResult Error(int statusCode, string code, string message)
        => Results.Json(new { code, message }, statusCode: statusCode);
}
