using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>设备激活页的后端。用户必须明确批准或拒绝，预授权也不能跳过这一步。</summary>
public static class DeviceActivationEndpoints
{
    public static void MapDeviceActivationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/oidc/device")
            .RequireAuthorization(CardoDefaults.AccountSessionPolicy)
            .RequireRateLimiting(OidcRateLimitPolicies.DeviceActivation);

        group.MapGet("", GetAsync);
        group.MapPost("/decision", DecideAsync);
    }

    private static async Task<IResult> GetAsync(
        string? user_code,
        ClaimsPrincipal principal,
        DeviceActivationService devices,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var session = AuthorizeSessionReader.Read(principal);
        if (session is null)
        {
            return Results.Unauthorized();
        }

        httpContext.Response.Headers.CacheControl = "no-store";

        var result = await devices.GetAsync(user_code, session.UserId, cancellationToken);
        return result.Status == DeviceActivationStatus.Ok && result.Details is not null
            ? Results.Ok(result.Details)
            : ToError(result.Status);
    }

    private static async Task<IResult> DecideAsync(
        DeviceActivationDecisionRequest request,
        ClaimsPrincipal principal,
        DeviceActivationService devices,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var session = AuthorizeSessionReader.Read(principal);
        if (session is null)
        {
            return Results.Unauthorized();
        }

        httpContext.Response.Headers.CacheControl = "no-store";

        var result = await devices.DecideAsync(
            request,
            session.UserId,
            session.Sid,
            session.AuthTime,
            session.Amr,
            cancellationToken);

        return result.Status == DeviceActivationStatus.Ok && result.State is not null
            ? Results.Ok(new DeviceActivationDecisionResponse(result.State))
            : ToError(result.Status);
    }

    private static IResult ToError(DeviceActivationStatus status)
        => status switch
        {
            DeviceActivationStatus.InvalidUserCode => LoginResultMapper.Error(
                StatusCodes.Status404NotFound,
                "invalid_user_code",
                "设备码无效或已过期。"),
            DeviceActivationStatus.AlreadyDecided => LoginResultMapper.Error(
                StatusCodes.Status409Conflict,
                "already_decided",
                "设备码已处理。"),
            DeviceActivationStatus.ClientUnavailable => LoginResultMapper.Error(
                StatusCodes.Status400BadRequest,
                "unauthorized_client",
                "客户端不可用。"),
            _ => LoginResultMapper.Error(
                StatusCodes.Status400BadRequest,
                "invalid_request",
                "设备码无法处理。"),
        };
}
