using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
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

        // Phase 2 统一入口：有效目录（含插件包/覆盖），与旧 plugin-catalog 等价。
        app.MapGet(
                "/api/gateway/deployments/{deploymentId:guid}/plugins",
                GetDeploymentCatalogAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));

        var overrides = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/plugins");
        overrides.MapGet("/overrides", ListOverridesAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));
        overrides.MapPut("/{name}/override", UpsertOverrideAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayWrite));
        overrides.MapDelete("/{name}/override", DeleteOverrideAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayWrite));
        overrides.MapPost("/{name}/enable", EnableAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayWrite));
        overrides.MapPost("/{name}/disable", DisableAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayWrite));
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

    private static async Task<IResult> ListOverridesAsync(
        Guid deploymentId,
        PluginOverrideService overrides,
        CancellationToken cancellationToken)
        => Results.Ok(await overrides.ListAsync(deploymentId, cancellationToken));

    private static async Task<IResult> UpsertOverrideAsync(
        Guid deploymentId,
        string name,
        PluginOverrideUpsertRequest request,
        HttpContext context,
        PluginOverrideService overrides,
        CancellationToken cancellationToken)
        => Results.Ok(await overrides.UpsertAsync(
            deploymentId,
            Uri.UnescapeDataString(name),
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteOverrideAsync(
        Guid deploymentId,
        string name,
        HttpContext context,
        PluginOverrideService overrides,
        CancellationToken cancellationToken)
    {
        await overrides.DeleteAsync(
            deploymentId,
            Uri.UnescapeDataString(name),
            ActorContext.From(context),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> EnableAsync(
        Guid deploymentId,
        string name,
        HttpContext context,
        PluginOverrideService overrides,
        CancellationToken cancellationToken)
        => Results.Ok(await overrides.SetEnabledAsync(
            deploymentId,
            Uri.UnescapeDataString(name),
            true,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DisableAsync(
        Guid deploymentId,
        string name,
        HttpContext context,
        PluginOverrideService overrides,
        CancellationToken cancellationToken)
        => Results.Ok(await overrides.SetEnabledAsync(
            deploymentId,
            Uri.UnescapeDataString(name),
            false,
            ActorContext.From(context),
            cancellationToken));
}
