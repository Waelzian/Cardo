using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class UnsafePluginEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapUnsafePluginEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/unsafe-plugins");

        group.MapGet("", GetAsync).RequireAuthorization(Read);
        group.MapPost("/request", RequestAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/approve", ApproveAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/disable", DisableAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        UnsafePluginService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetAsync(deploymentId, cancellationToken));

    private static async Task<IResult> RequestAsync(
        Guid deploymentId,
        UnsafePluginRequestCreate request,
        HttpContext context,
        UnsafePluginService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.RequestAsync(
            deploymentId,
            request ?? new UnsafePluginRequestCreate(null),
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ApproveAsync(
        Guid deploymentId,
        UnsafePluginApproveRequest request,
        HttpContext context,
        UnsafePluginService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ApproveAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DisableAsync(
        Guid deploymentId,
        HttpContext context,
        UnsafePluginService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.DisableAsync(
            deploymentId,
            ActorContext.From(context),
            cancellationToken));
}
