using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>
/// 边缘路由策略登记：APISIX 路由 ID 到保护类型、资源与必需 Scope 的映射。
/// M1 用于身份边缘验收；M2 的编译/发布写入同一张表。
/// </summary>
public static class RoutePolicyEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapRoutePolicyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/control/route-policies");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/{routeId}", GetAsync).RequireAuthorization(Read);
        group.MapPut("/{routeId}", UpsertAsync).RequireAuthorization(Write);
        group.MapDelete("/{routeId}", DeleteAsync).RequireAuthorization(Write);
    }

    private static async Task<IResult> ListAsync(
        RoutePolicyService policies,
        CancellationToken cancellationToken)
        => Results.Ok(await policies.ListAsync(cancellationToken));

    private static async Task<IResult> GetAsync(
        string routeId,
        RoutePolicyService policies,
        CancellationToken cancellationToken)
        => Results.Ok(await policies.GetAsync(routeId, cancellationToken));

    private static async Task<IResult> UpsertAsync(
        string routeId,
        RoutePolicyRequest request,
        HttpContext context,
        RoutePolicyService policies,
        CancellationToken cancellationToken)
        => Results.Ok(await policies.UpsertAsync(
            routeId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        string routeId,
        HttpContext context,
        RoutePolicyService policies,
        CancellationToken cancellationToken)
    {
        await policies.DeleteAsync(routeId, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }
}
