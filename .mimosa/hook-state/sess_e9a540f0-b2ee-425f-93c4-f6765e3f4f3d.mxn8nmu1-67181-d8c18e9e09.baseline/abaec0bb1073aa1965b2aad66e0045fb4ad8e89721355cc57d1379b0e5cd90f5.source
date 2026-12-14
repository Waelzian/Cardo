using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class RouteEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapRouteEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/routes", ListAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/routes", CreateAsync)
            .RequireAuthorization(Write);

        var group = app.MapGroup("/api/gateway/routes");
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Write);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Write);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        Guid? applicationId,
        string? kind,
        int? page,
        int? pageSize,
        string? search,
        RouteService routes,
        CancellationToken cancellationToken)
        => Results.Ok(await routes.ListAsync(
            deploymentId,
            applicationId,
            kind,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        RouteService routes,
        CancellationToken cancellationToken)
        => Results.Ok(await routes.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        RouteUpsertRequest request,
        HttpContext context,
        RouteService routes,
        CancellationToken cancellationToken)
        => Results.Ok(await routes.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateRouteRequest request,
        HttpContext context,
        RouteService routes,
        CancellationToken cancellationToken)
        => Results.Ok(await routes.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        RouteService routes,
        CancellationToken cancellationToken)
    {
        await routes.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
