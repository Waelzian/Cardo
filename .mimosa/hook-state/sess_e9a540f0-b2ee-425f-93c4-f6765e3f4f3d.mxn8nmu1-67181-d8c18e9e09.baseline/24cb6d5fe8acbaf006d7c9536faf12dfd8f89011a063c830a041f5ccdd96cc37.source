using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>只读资源浏览器与显式刷新；不提供写 APISIX 的入口。</summary>
public static class ResourceBrowserEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapResourceBrowserEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/resources");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/{kind}/{resourceId}", GetAsync).RequireAuthorization(Read);
        group.MapPost("/refresh", RefreshAsync).RequireAuthorization(Write);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        string? kind,
        bool? managed,
        int? page,
        int? pageSize,
        string? search,
        GatewayResourceBrowserService resources,
        CancellationToken cancellationToken)
        => Results.Ok(await resources.ListAsync(
            deploymentId,
            kind,
            managed,
            search,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        GatewayResourceBrowserService resources,
        CancellationToken cancellationToken)
        => Results.Ok(await resources.GetAsync(deploymentId, kind, resourceId, cancellationToken));

    private static async Task<IResult> RefreshAsync(
        Guid deploymentId,
        GatewayResourceBrowserService resources,
        CancellationToken cancellationToken)
        => Results.Ok(await resources.RefreshAsync(deploymentId, cancellationToken));
}
