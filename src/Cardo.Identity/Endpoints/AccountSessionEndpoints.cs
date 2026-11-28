using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>浏览器内多账号：列出、切换、移除。活动账号仍由会话 Cookie 表示。</summary>
public static class AccountSessionEndpoints
{
    public static void MapAccountSessionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapGet("/accounts", ListAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.Accounts);
        group.MapPost("/accounts/{userId:guid}/activate", ActivateAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.Accounts);
        group.MapDelete("/accounts/{userId:guid}", RemoveAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.Accounts);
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
        SessionViewBuilder views,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        var result = await accounts.ActivateAsync(httpContext, userId, cancellationToken);

        return result.Status switch
        {
            AccountActivationStatus.Activated when result.User is not null => Results.Ok(
                new AccountActivationResponse(await views.BuildAsync(result.User, cancellationToken))),
            AccountActivationStatus.RequiresReauth => LoginResultMapper.Error(
                StatusCodes.Status403Forbidden,
                "reauth_required",
                "该账号需要重新验证。"),
            _ => LoginResultMapper.Error(
                StatusCodes.Status404NotFound,
                "account_not_found",
                "该账号已不可用。"),
        };
    }

    private static async Task<IResult> RemoveAsync(
        Guid userId,
        HttpContext httpContext,
        AccountSessionService accounts,
        SessionViewBuilder views,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        var result = await accounts.RemoveAsync(httpContext, userId, cancellationToken);
        if (!result.Found)
        {
            return LoginResultMapper.Error(
                StatusCodes.Status404NotFound,
                "account_not_found",
                "该账号已不可用。");
        }

        return Results.Ok(new AccountSessionResponse(
            result.ActiveUser is null
                ? null
                : await views.BuildAsync(result.ActiveUser, cancellationToken)));
    }
}
