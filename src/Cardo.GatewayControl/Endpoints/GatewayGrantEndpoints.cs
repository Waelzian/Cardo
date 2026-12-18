using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>物理网关环境授权管理接口（仅平台管理员）。</summary>
public static class GatewayGrantEndpoints
{
    private static readonly string PlatformAdmin = PermissionPolicies.For(CardoPermissions.PlatformAdmin);

    public static void MapGatewayGrantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/grants")
            .RequireAuthorization(PlatformAdmin);

        group.MapGet(string.Empty, ListAsync);
        group.MapPut("/{environmentId:guid}", UpsertAsync);
        group.MapDelete("/{environmentId:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        GatewayGrantService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(deploymentId, cancellationToken));

    private static async Task<IResult> UpsertAsync(
        Guid deploymentId,
        Guid environmentId,
        UpsertGatewayGrantRequest request,
        HttpContext context,
        GatewayGrantService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.UpsertAsync(
            deploymentId,
            environmentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid deploymentId,
        Guid environmentId,
        HttpContext context,
        GatewayGrantService service,
        CancellationToken cancellationToken)
    {
        await service.DeleteAsync(
            deploymentId,
            environmentId,
            ActorContext.From(context),
            cancellationToken);
        return Results.NoContent();
    }
}
