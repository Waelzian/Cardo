using System.Security.Claims;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

/// <summary>配置应用状态与重试。状态接口禁止缓存，重试只重放当前 pointer 版本。</summary>
public static class GatewayConfigEndpoints
{
    public static void MapGatewayConfigEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/config/status", GetStatusAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayRead));

        app.MapPost("/api/gateway/config/apply", RetryAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static IResult GetStatusAsync(
        GatewayConfigurationStatus status,
        HttpContext httpContext)
    {
        httpContext.Response.Headers.CacheControl = "no-store";
        return Results.Ok(GatewayContractMapper.ToStatusResponse(status));
    }

    private static async Task<IResult> RetryAsync(
        GatewayConfigApplyService apply,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var outcome = await apply.RetryAsync(
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        httpContext.Response.Headers.CacheControl = "no-store";
        return Results.Ok(GatewayContractMapper.ToResponse(outcome));
    }
}
