using Cardo.ControlPanel.Contracts;
using Cardo.ControlPanel.Services;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ControlPanel.Endpoints;

/// <summary>节点/容器/应用部署指向网关的一键暴露与回查。</summary>
public static class GatewayExposeEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapGatewayExposeEndpoints(this IEndpointRouteBuilder app)
    {
        var exposures = app.MapGroup("/api/gateway/exposures");

        exposures.MapGet(string.Empty, ListAsync).RequireAuthorization(Read);
        exposures.MapPost(string.Empty, ExposeAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        exposures.MapDelete("/{routeId:guid}", RemoveAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        string sourceType,
        string sourceId,
        GatewayExposeService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(sourceType, sourceId, cancellationToken));

    private static async Task<IResult> ExposeAsync(
        ExposeToGatewayRequest request,
        HttpContext context,
        GatewayExposeService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ExposeAsync(
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RemoveAsync(
        Guid routeId,
        HttpContext context,
        GatewayExposeService service,
        CancellationToken cancellationToken)
    {
        await service.RemoveAsync(routeId, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
