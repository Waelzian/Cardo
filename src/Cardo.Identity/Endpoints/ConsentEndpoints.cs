using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>同意页的后端。请求必须是 pending、浏览器 nonce 匹配、用户一致。</summary>
public static class ConsentEndpoints
{
    public static void MapConsentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/oidc/authorization-requests")
            .RequireAuthorization(CardoDefaults.AccountSessionPolicy)
            .RequireRateLimiting(OidcRateLimitPolicies.Consent);

        group.MapGet("/{requestId:guid}", GetAsync);
        group.MapPost("/{requestId:guid}/decision", DecideAsync);
    }

    private static async Task<IResult> GetAsync(
        Guid requestId,
        ClaimsPrincipal principal,
        ConsentInteractionService consents,
        AuthorizationRequestStore requests,
        AuthorizationRequestCookie requestCookies,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var session = AuthorizeSessionReader.Read(principal);
        if (session is null)
        {
            return Results.Unauthorized();
        }

        httpContext.Response.Headers.CacheControl = "no-store";

        var request = await requests.FindAsync(requestId, cancellationToken);
        var browserMatches = request is not null
                             && requestCookies.Matches(httpContext, requestId, request.BrowserNonce);

        var result = await consents.GetAsync(
            requestId,
            browserMatches,
            session,
            cancellationToken);

        if (result.Status == ConsentInteractionStatus.Ok && result.Details is not null)
        {
            return Results.Ok(result.Details);
        }

        return ToError(result.Status);
    }

    private static async Task<IResult> DecideAsync(
        Guid requestId,
        ConsentDecisionRequest decision,
        ClaimsPrincipal principal,
        ConsentInteractionService consents,
        AuthorizationRequestStore requests,
        AuthorizationRequestCookie requestCookies,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var session = AuthorizeSessionReader.Read(principal);
        if (session is null)
        {
            return Results.Unauthorized();
        }

        httpContext.Response.Headers.CacheControl = "no-store";

        var request = await requests.FindAsync(requestId, cancellationToken);
        var browserMatches = request is not null
                             && requestCookies.Matches(httpContext, requestId, request.BrowserNonce);

        var result = await consents.DecideAsync(
            requestId,
            browserMatches,
            session,
            decision,
            cancellationToken);

        if (result.Status == ConsentInteractionStatus.Ok && result.RedirectUrl is not null)
        {
            // 批准后仍要回到 /connect/authorize 发码；浏览器 nonce 必须保留到那时。
            // 拒绝会直接返回客户端回调，不再需要该请求。
            if (!decision.Approve)
            {
                requestCookies.Remove(httpContext, requestId);
            }

            return Results.Ok(new ConsentDecisionResponse(result.RedirectUrl));
        }

        return ToError(result.Status);
    }

    private static IResult ToError(ConsentInteractionStatus status)
        => status switch
        {
            ConsentInteractionStatus.NotFound => Results.NotFound(),
            ConsentInteractionStatus.BrowserMismatch => LoginResultMapper.Error(
                StatusCodes.Status400BadRequest,
                "invalid_request",
                "浏览器校验失败，请重新发起登录。"),
            ConsentInteractionStatus.Expired => LoginResultMapper.Error(
                StatusCodes.Status410Gone,
                "expired",
                "授权请求已过期。"),
            ConsentInteractionStatus.AlreadyDecided => LoginResultMapper.Error(
                StatusCodes.Status409Conflict,
                "already_decided",
                "授权请求已处理。"),
            ConsentInteractionStatus.UserMismatch => LoginResultMapper.Error(
                StatusCodes.Status403Forbidden,
                "user_mismatch",
                "当前登录用户与授权请求不一致。"),
            ConsentInteractionStatus.ClientUnavailable => LoginResultMapper.Error(
                StatusCodes.Status400BadRequest,
                "unauthorized_client",
                "客户端不可用。"),
            _ => LoginResultMapper.Error(
                StatusCodes.Status400BadRequest,
                "invalid_request",
                "授权请求无法处理。"),
        };
}
