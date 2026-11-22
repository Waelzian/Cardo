using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class ClusterEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapClusterEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/clusters", ListAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/clusters", CreateAsync)
            .RequireAuthorization(Write);

        var clusters = app.MapGroup("/api/gateway/clusters");
        clusters.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        clusters.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Write);
        clusters.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Write);

        clusters.MapGet("/{id:guid}/destinations", ListDestinationsAsync).RequireAuthorization(Read);
        clusters.MapPost("/{id:guid}/destinations", CreateDestinationAsync).RequireAuthorization(Write);

        var destinations = app.MapGroup("/api/gateway/destinations");
        destinations.MapPut("/{id:guid}", UpdateDestinationAsync).RequireAuthorization(Write);
        destinations.MapDelete("/{id:guid}", DeleteDestinationAsync).RequireAuthorization(Write);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        int? page,
        int? pageSize,
        string? search,
        ClusterService clusters,
        CancellationToken cancellationToken)
        => Results.Ok(await clusters.ListAsync(
            deploymentId,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        ClusterService clusters,
        CancellationToken cancellationToken)
        => Results.Ok(await clusters.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        ClusterUpsertRequest request,
        HttpContext context,
        ClusterService clusters,
        CancellationToken cancellationToken)
        => Results.Ok(await clusters.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateClusterRequest request,
        HttpContext context,
        ClusterService clusters,
        CancellationToken cancellationToken)
        => Results.Ok(await clusters.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        ClusterService clusters,
        CancellationToken cancellationToken)
    {
        await clusters.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListDestinationsAsync(
        Guid id,
        ClusterService clusters,
        CancellationToken cancellationToken)
        => Results.Ok(await clusters.ListDestinationsAsync(id, cancellationToken));

    private static async Task<IResult> CreateDestinationAsync(
        Guid id,
        CreateDestinationRequest request,
        HttpContext context,
        ClusterService clusters,
        CancellationToken cancellationToken)
        => Results.Ok(await clusters.CreateDestinationAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateDestinationAsync(
        Guid id,
        UpdateDestinationRequest request,
        HttpContext context,
        ClusterService clusters,
        CancellationToken cancellationToken)
        => Results.Ok(await clusters.UpdateDestinationAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteDestinationAsync(
        Guid id,
        HttpContext context,
        ClusterService clusters,
        CancellationToken cancellationToken)
    {
        await clusters.DeleteDestinationAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
