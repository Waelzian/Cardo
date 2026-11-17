using System.Security.Claims;
using Mc609.IdP.Models;
using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

/// <summary>浏览器内多账号：列出、切换、移除与退出。活动账号仍由会话 Cookie 表示。</summary>
public static class AccountSessionEndpoints
{
    public static void MapAccountSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapGet("/accounts", ListAsync);
        group.MapPost("/accounts/{userId:guid}/activate", ActivateAsync);
        group.MapDelete("/accounts/{userId:guid}", RemoveAsync);
        group.MapPost("/logout", LogoutAsync).RequireAuthorization();
    }

    private static async Task<IResult> ListAsync(
        HttpContext httpContext,
        AccountSessionService accounts,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        var list = await accounts.ListAsync(httpContext, cancellationToken);

        return Results.Ok(new AccountsResponse(
            list
                .Select(account => new AccountSummaryResponse(
                    account.UserId,
                    account.UserName,
                    account.DisplayName,
                    account.IsCurrent,
                    account.IsPlatformAdmin && !account.IsCurrent))
                .ToList(),
            AccountJarCookie.MaxAccounts));
    }

    private static async Task<IResult> ActivateAsync(
        Guid userId,
        HttpContext httpContext,
        AccountSessionService accounts,
        UserViewBuilder views,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        var result = await accounts.ActivateAsync(httpContext, userId, cancellationToken);

        return result.Status switch
        {
            AccountActivationStatus.Activated when result.User is not null => Results.Ok(
                new AccountActivationResponse(await views.BuildAsync(result.User, cancellationToken))),
            AccountActivationStatus.RequiresReauth => Results.Json(
                new ApiError("reauth_required", "该账号需要重新验证。"),
                statusCode: StatusCodes.Status403Forbidden),
            _ => Results.Json(
                new ApiError("account_not_found", "该账号已不可用。"),
                statusCode: StatusCodes.Status404NotFound),
        };
    }

    private static async Task<IResult> RemoveAsync(
        Guid userId,
        HttpContext httpContext,
        AccountSessionService accounts,
        UserViewBuilder views,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        var result = await accounts.RemoveAsync(httpContext, userId, cancellationToken);
        if (!result.Found)
        {
            return Results.Json(
                new ApiError("account_not_found", "该账号已不可用。"),
                statusCode: StatusCodes.Status404NotFound);
        }

        return Results.Ok(new AccountSessionResponse(
            result.ActiveUser is null
                ? null
                : await views.BuildAsync(result.ActiveUser, cancellationToken)));
    }

    private static async Task<IResult> LogoutAsync(
        HttpContext httpContext,
        ClaimsPrincipal principal,
        AccountSessionService accounts,
        UserViewBuilder views,
        CancellationToken cancellationToken)
    {
        var sid = principal.GetSessionId();
        var userId = principal.GetUserId();
        if (sid is null || userId is null)
        {
            return Results.Unauthorized();
        }

        httpContext.Response.Headers.CacheControl = "no-store";

        var result = await accounts.LogoutAsync(httpContext, sid.Value, userId.Value, cancellationToken);

        return Results.Ok(new AccountSessionResponse(
            result.ActiveUser is null
                ? null
                : await views.BuildAsync(result.ActiveUser, cancellationToken)));
    }
}
