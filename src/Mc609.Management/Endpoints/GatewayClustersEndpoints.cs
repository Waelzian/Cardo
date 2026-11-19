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

public static class GatewayClustersEndpoints
{
    public static void MapGatewayClustersEndpoints(this IEndpointRouteBuilder app)
    {
        var clusters = app.MapGroup("/api/gateway/clusters");

        clusters.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayRead));
        clusters.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayRead));
        clusters.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        clusters.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        clusters.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        clusters.MapPost("/{id:guid}/destinations", CreateDestinationAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapPut("/api/gateway/destinations/{id:guid}", UpdateDestinationAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        app.MapDelete("/api/gateway/destinations/{id:guid}", DeleteDestinationAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        GatewayClusterService clusters,
        CancellationToken cancellationToken)
    {
        var items = await clusters.ListAsync(cancellationToken);
        return Results.Ok(items.Select(GatewayContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        GatewayClusterService clusters,
        CancellationToken cancellationToken)
        => Results.Ok(GatewayContractMapper.ToResponse(await clusters.GetAsync(id, cancellationToken)));

    private static async Task<IResult> CreateAsync(
        CreateGatewayClusterRequest request,
        GatewayClusterService clusters,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var metadata = GatewayYarpRequestResolver.Resolve(
            request.Metadata,
            request.Yarp,
            $"集群 {request.Name}");

        var result = await clusters.CreateAsync(
            new CreateGatewayClusterInput(
                request.Name,
                request.DisplayName,
                request.Description,
                request.Enabled,
                metadata),
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayClusterDetailResponse>(
            GatewayContractMapper.ToResponse(result.Value),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateGatewayClusterRequest request,
        GatewayClusterService clusters,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var metadata = GatewayYarpRequestResolver.Resolve(
            request.Metadata,
            request.Yarp,
            $"集群 {request.Name}");

        var result = await clusters.UpdateAsync(
            id,
            new UpdateGatewayClusterInput(
                request.Name,
                request.DisplayName,
                request.Description,
                request.Enabled,
                metadata),
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayClusterDetailResponse>(
            GatewayContractMapper.ToResponse(result.Value),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        GatewayClusterService clusters,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await clusters.DeleteAsync(
            id,
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayDeleteResponse>(
            new GatewayDeleteResponse(result.Value.CascadedRoutes),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> CreateDestinationAsync(
        Guid id,
        CreateGatewayDestinationRequest request,
        GatewayClusterService clusters,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await clusters.CreateDestinationAsync(
            id,
            new CreateGatewayDestinationInput(
                request.Name,
                request.Address,
                request.Host,
                request.Enabled,
                request.Metadata ?? new Dictionary<string, string>()),
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayDestinationResponse>(
            GatewayContractMapper.ToResponse(result.Value),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> UpdateDestinationAsync(
        Guid id,
        UpdateGatewayDestinationRequest request,
        GatewayClusterService clusters,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await clusters.UpdateDestinationAsync(
            id,
            new UpdateGatewayDestinationInput(
                request.Name,
                request.Address,
                request.Host,
                request.Enabled,
                request.Metadata ?? new Dictionary<string, string>()),
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayDestinationResponse>(
            GatewayContractMapper.ToResponse(result.Value),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> DeleteDestinationAsync(
        Guid id,
        GatewayClusterService clusters,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await clusters.DeleteDestinationAsync(
            id,
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayDeleteResponse>(
            new GatewayDeleteResponse(result.Value.CascadedRoutes),
            GatewayContractMapper.ToResponse(result.Apply)));
    }
}
