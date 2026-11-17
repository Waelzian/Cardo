using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", LoginAsync)
            .RequireRateLimiting(RateLimitPolicies.Login);
        group.MapPost("/logout", LogoutAsync).RequireAuthorization();
        group.MapGet("/me", MeAsync).RequireAuthorization();
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        LoginService login,
        UserViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userNameError = Validation.ValidateUserName(request.UserName);
        if (userNameError is not null
            || string.IsNullOrEmpty(request.Password)
            || request.Password.Length > PasswordPolicy.MaxLength)
        {
            return Error(StatusCodes.Status401Unauthorized, "invalid_credentials", "登录名或密码不正确。");
        }

        var outcome = await login.LoginAsync(
            request.UserName,
            request.Password,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    internal static async Task<IResult> ToResultAsync(
        LoginOutcome outcome,
        UserViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        switch (outcome.Status)
        {
            case LoginStatus.Success when outcome.User is not null
                                         && outcome.SessionId is not null
                                         && outcome.SessionExpiresAt is not null:
                var sid = Guid.Parse(outcome.SessionId);
                await rotation.RevokePreviousAsync(httpContext, sid, cancellationToken);
                SessionCookie.Write(httpContext, sid, outcome.SessionExpiresAt.Value);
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

    private static async Task<IResult> LogoutAsync(
        HttpContext httpContext,
        System.Security.Claims.ClaimsPrincipal principal,
        SessionStore sessions,
        TokenRevocationStore revocations,
        CancellationToken cancellationToken)
    {
        var sid = principal.GetSessionId();
        if (sid is not null)
        {
            await sessions.RevokeAsync(sid.Value, principal.GetUserId(), cancellationToken);
            await revocations.RevokeBySessionAsync(sid.Value, cancellationToken);
        }

        SessionCookie.Clear(httpContext);
        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        UserViewBuilder views,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var user = await users.FindByIdAsync(userId.Value, cancellationToken);
        if (user is null || user.Status != UserStatuses.Active)
        {
            return Results.Unauthorized();
        }

        return Results.Ok(await views.BuildAsync(user, cancellationToken));
    }

    internal static IResult Error(int statusCode, string code, string message)
        => Results.Json(new ApiError(code, message), statusCode: statusCode);
}
