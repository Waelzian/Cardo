using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class ApplicationEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapApplicationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/applications", ListAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/applications", CreateAsync)
            .RequireAuthorization(Write);

        var group = app.MapGroup("/api/gateway/applications");
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Write);
        group.MapDelete("/{id:guid}", DeleteAsync).RequireAuthorization(Write);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        int? page,
        int? pageSize,
        string? search,
        ApplicationService applications,
        CancellationToken cancellationToken)
        => Results.Ok(await applications.ListAsync(
            deploymentId,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        ApplicationService applications,
        CancellationToken cancellationToken)
        => Results.Ok(await applications.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        CreateApplicationRequest request,
        HttpContext context,
        ApplicationService applications,
        CancellationToken cancellationToken)
        => Results.Ok(await applications.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateApplicationRequest request,
        HttpContext context,
        ApplicationService applications,
        CancellationToken cancellationToken)
        => Results.Ok(await applications.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        ApplicationService applications,
        CancellationToken cancellationToken)
    {
        await applications.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
