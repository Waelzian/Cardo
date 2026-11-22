using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class EnvironmentEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapEnvironmentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/environments");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync).RequireAuthorization(Write);
        group.MapGet("/{envId:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPut("/{envId:guid}", UpdateAsync).RequireAuthorization(Write);
        group.MapDelete("/{envId:guid}", DeleteAsync).RequireAuthorization(Write);
    }

    private static async Task<IResult> ListAsync(
        int? page,
        int? pageSize,
        string? search,
        EnvironmentService environments,
        CancellationToken cancellationToken)
        => Results.Ok(await environments.ListAsync(
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid envId,
        EnvironmentService environments,
        CancellationToken cancellationToken)
        => Results.Ok(await environments.GetAsync(envId, cancellationToken));

    private static async Task<IResult> CreateAsync(
        CreateEnvironmentRequest request,
        HttpContext context,
        EnvironmentService environments,
        CancellationToken cancellationToken)
        => Results.Ok(await environments.CreateAsync(
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid envId,
        UpdateEnvironmentRequest request,
        HttpContext context,
        EnvironmentService environments,
        CancellationToken cancellationToken)
        => Results.Ok(await environments.UpdateAsync(
            envId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid envId,
        HttpContext context,
        EnvironmentService environments,
        CancellationToken cancellationToken)
    {
        await environments.DeleteAsync(envId, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
