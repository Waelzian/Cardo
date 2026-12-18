using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>物理节点对项目环境的部署授权与沙箱配额管理接口（仅平台管理员）。</summary>
public static class NodeGrantEndpoints
{
    private static readonly string PlatformAdmin = PermissionPolicies.For(CardoPermissions.PlatformAdmin);

    public static void MapNodeGrantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/servers/{nodeId:guid}/grants")
            .RequireAuthorization(PlatformAdmin);

        group.MapGet(string.Empty, ListAsync);
        group.MapPut("/{environmentId:guid}", UpsertAsync);
        group.MapDelete("/{environmentId:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(
        Guid nodeId,
        NodeGrantService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(nodeId, cancellationToken));

    private static async Task<IResult> UpsertAsync(
        Guid nodeId,
        Guid environmentId,
        UpsertNodeGrantRequest request,
        HttpContext context,
        NodeGrantService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.UpsertAsync(
            nodeId,
            environmentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid nodeId,
        Guid environmentId,
        HttpContext context,
        NodeGrantService service,
        CancellationToken cancellationToken)
    {
        await service.DeleteAsync(
            nodeId,
            environmentId,
            ActorContext.From(context),
            cancellationToken);
        return Results.NoContent();
    }
}
