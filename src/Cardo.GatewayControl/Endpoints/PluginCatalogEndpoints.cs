using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class PluginCatalogEndpoints
{
    public static void MapPluginCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/plugin-catalog", GetTyped)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));

        app.MapGet(
                "/api/gateway/deployments/{deploymentId:guid}/plugin-catalog",
                GetDeploymentCatalogAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));

        app.MapGet(
                "/api/gateway/deployments/{deploymentId:guid}/plugin-schemas",
                GetSchemasAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));
    }

    private static IResult GetTyped() => Results.Ok(PluginCatalog.ToResponse());

    private static async Task<IResult> GetDeploymentCatalogAsync(
        Guid deploymentId,
        PluginCatalogService catalog,
        CancellationToken cancellationToken)
        => Results.Ok(await catalog.GetAsync(deploymentId, cancellationToken));

    private static async Task<IResult> GetSchemasAsync(
        Guid deploymentId,
        PluginCatalogService catalog,
        CancellationToken cancellationToken)
        => Results.Ok(await catalog.GetSchemasAsync(deploymentId, cancellationToken));
}
