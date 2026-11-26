using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class PluginMetadataEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapPluginMetadataEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/api/gateway/deployments/{deploymentId:guid}/plugin-metadata",
                ListAsync)
            .RequireAuthorization(Read);

        app.MapPut(
                "/api/gateway/deployments/{deploymentId:guid}/plugin-metadata/{plugin}",
                SaveAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapDelete(
                "/api/gateway/deployments/{deploymentId:guid}/plugin-metadata/{plugin}",
                DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        PluginMetadataService metadata,
        CancellationToken cancellationToken)
        => Results.Ok(await metadata.ListAsync(deploymentId, cancellationToken));

    private static async Task<IResult> SaveAsync(
        Guid deploymentId,
        string plugin,
        PluginMetadataUpsertRequest request,
        HttpContext context,
        PluginMetadataService metadata,
        CancellationToken cancellationToken)
        => Results.Ok(await metadata.SaveAsync(
            deploymentId,
            plugin,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid deploymentId,
        string plugin,
        HttpContext context,
        PluginMetadataService metadata,
        CancellationToken cancellationToken)
    {
        await metadata.DeleteAsync(
            deploymentId,
            plugin,
            ActorContext.From(context),
            cancellationToken);
        return Results.NoContent();
    }
}
