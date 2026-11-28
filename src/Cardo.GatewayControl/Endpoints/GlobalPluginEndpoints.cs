using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class GlobalPluginEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapGlobalPluginEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/global-plugins", GetAsync)
            .RequireAuthorization(Read);
        app.MapPut("/api/gateway/deployments/{deploymentId:guid}/global-plugins", SaveAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        GlobalPluginService plugins,
        CancellationToken cancellationToken)
        => Results.Ok(await plugins.GetAsync(deploymentId, cancellationToken));

    private static async Task<IResult> SaveAsync(
        Guid deploymentId,
        GlobalPluginUpsertRequest request,
        HttpContext context,
        GlobalPluginService plugins,
        CancellationToken cancellationToken)
        => Results.Ok(await plugins.SaveAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));
}
