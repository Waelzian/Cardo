using System.Security.Claims;
using Mc609.Gateway.Models;
using Mc609.Gateway.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class GatewayRoutesEndpoints
{
    public static void MapGatewayRoutesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/gateway/applications/{applicationId:guid}/routes", CreateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapPut("/api/gateway/routes/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapDelete("/api/gateway/routes/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> CreateAsync(
        Guid applicationId,
        CreateGatewayRouteRequest request,
        GatewayRouteService routes,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var metadata = GatewayYarpRequestResolver.Resolve(
            request.Metadata,
            request.Yarp,
            $"路由 {request.Name}");

        var result = await routes.CreateAsync(
            applicationId,
            new CreateGatewayRouteInput(
                request.Name,
                request.DisplayName,
                request.ClusterId,
                request.Protection,
                request.ResourceIdentifier,
                request.RequiredScopes ?? [],
                request.StripAuthorization,
                request.Hosts ?? [],
                request.PathPrefix,
                request.PathPattern,
                request.StripPrefix,
                request.Methods ?? [],
                request.Order,
                metadata,
                request.Enabled),
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayRouteResponse>(
            GatewayContractMapper.ToResponse(result.Value),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateGatewayRouteRequest request,
        GatewayRouteService routes,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var metadata = GatewayYarpRequestResolver.Resolve(
            request.Metadata,
            request.Yarp,
            $"路由 {request.Name}");

        var result = await routes.UpdateAsync(
            id,
            new UpdateGatewayRouteInput(
                request.Name,
                request.DisplayName,
                request.ClusterId,
                request.Protection,
                request.ResourceIdentifier,
                request.RequiredScopes ?? [],
                request.StripAuthorization,
                request.Hosts ?? [],
                request.PathPrefix,
                request.PathPattern,
                request.StripPrefix,
                request.Methods ?? [],
                request.Order,
                metadata,
                request.Enabled),
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayRouteResponse>(
            GatewayContractMapper.ToResponse(result.Value),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        GatewayRouteService routes,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await routes.DeleteAsync(
            id,
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayDeleteResponse>(
            new GatewayDeleteResponse(result.Value.CascadedRoutes),
            GatewayContractMapper.ToResponse(result.Apply)));
    }
}
