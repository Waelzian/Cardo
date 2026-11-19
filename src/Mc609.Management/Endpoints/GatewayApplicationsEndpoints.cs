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

/// <summary>网关业务应用。读要 gateway.read，写要 gateway.write 且做 mfa 级 step-up。</summary>
public static class GatewayApplicationsEndpoints
{
    public static void MapGatewayApplicationsEndpoints(this IEndpointRouteBuilder app)
    {
        var applications = app.MapGroup("/api/gateway/applications");

        applications.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayRead));
        applications.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayRead));
        applications.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        applications.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        applications.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        GatewayApplicationService applications,
        CancellationToken cancellationToken)
    {
        var items = await applications.ListAsync(cancellationToken);
        return Results.Ok(items.Select(GatewayContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        GatewayApplicationService applications,
        CancellationToken cancellationToken)
        => Results.Ok(GatewayContractMapper.ToResponse(
            await applications.GetAsync(id, cancellationToken)));

    private static async Task<IResult> CreateAsync(
        CreateGatewayApplicationRequest request,
        GatewayApplicationService applications,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await applications.CreateAsync(
            new CreateGatewayApplicationInput(
                request.Name,
                request.DisplayName,
                request.Description,
                request.Enabled),
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayApplicationDetailResponse>(
            GatewayContractMapper.ToResponse(result.Value),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateGatewayApplicationRequest request,
        GatewayApplicationService applications,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await applications.UpdateAsync(
            id,
            new UpdateGatewayApplicationInput(
                request.Name,
                request.DisplayName,
                request.Description,
                request.Enabled),
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayApplicationDetailResponse>(
            GatewayContractMapper.ToResponse(result.Value),
            GatewayContractMapper.ToResponse(result.Apply)));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        GatewayApplicationService applications,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await applications.DeleteAsync(
            id,
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(new GatewaySaveResponse<GatewayDeleteResponse>(
            new GatewayDeleteResponse(result.Value.CascadedRoutes),
            GatewayContractMapper.ToResponse(result.Apply)));
    }
}
