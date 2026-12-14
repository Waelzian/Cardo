using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>网关实例与端点管理；部署级 AdminUrl 由主实例端点投影维护。</summary>
public static class InstanceEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapInstanceEndpoints(this IEndpointRouteBuilder app)
    {
        var deploymentInstances = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/instances");
        deploymentInstances.MapGet("", ListAsync).RequireAuthorization(Read);
        deploymentInstances.MapPost("", CreateAsync).RequireAuthorization(Write);

        var instances = app.MapGroup("/api/gateway/instances");
        instances.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Write);
        instances.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        GatewayInstanceService instances,
        CancellationToken cancellationToken)
        => Results.Ok(await instances.ListAsync(deploymentId, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        GatewayInstanceInput request,
        HttpContext context,
        GatewayInstanceService instances,
        CancellationToken cancellationToken)
        => Results.Ok(await instances.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        GatewayInstanceInput request,
        HttpContext context,
        GatewayInstanceService instances,
        CancellationToken cancellationToken)
        => Results.Ok(await instances.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        GatewayInstanceService instances,
        CancellationToken cancellationToken)
    {
        await instances.DeleteAsync(
            id,
            ActorContext.From(context),
            cancellationToken);

        return Results.NoContent();
    }
}
