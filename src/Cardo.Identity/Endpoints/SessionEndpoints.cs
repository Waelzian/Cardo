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
            return LoginResultMapper.Error(
                StatusCodes.Status401Unauthorized,
                "invalid_credentials",
                "登录名或密码不正确。");
        }

        var outcome = await login.LoginAsync(
            request.UserName,
            request.Password,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await LoginResultMapper.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    private static async Task<IResult> MeAsync(
        ClaimsPrincipal principal,
        UserService users,
        SessionViewBuilder views,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        return user is null
            ? Results.Unauthorized()
            : Results.Ok(await views.BuildAsync(user, cancellationToken));
    }

    private static async Task<IResult> LogoutAsync(
        ClaimsPrincipal principal,
        AccountSessionService accounts,
        SessionViewBuilder views,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (principal.GetSessionId() is not { } sid || principal.GetUserId() is not { } userId)
        {
            return Results.Unauthorized();
        }

        var result = await accounts.LogoutAsync(httpContext, sid, userId, cancellationToken);

        return Results.Ok(new LogoutResponse(
            result.ActiveUser is null
                ? null
                : await views.BuildAsync(result.ActiveUser, cancellationToken)));
    }
}
