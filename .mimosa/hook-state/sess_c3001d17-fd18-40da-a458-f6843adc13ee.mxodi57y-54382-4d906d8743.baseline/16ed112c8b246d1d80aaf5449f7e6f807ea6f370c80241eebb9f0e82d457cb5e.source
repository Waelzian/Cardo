using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class ResourcePatchEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapResourcePatchEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(
            "/api/gateway/deployments/{deploymentId:guid}/resources/{kind}/{resourceId}/patch");

        group.MapGet("", GetAsync).RequireAuthorization(Read);
        group.MapPut("", SaveAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        ResourcePatchService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetAsync(deploymentId, kind, resourceId, cancellationToken));

    private static async Task<IResult> SaveAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        SaveResourcePatchRequest request,
        HttpContext context,
        ResourcePatchService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.SaveAsync(
            deploymentId,
            kind,
            resourceId,
            request ?? new SaveResourcePatchRequest(null, null),
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        HttpContext context,
        ResourcePatchService service,
        CancellationToken cancellationToken)
    {
        await service.DeleteAsync(
            deploymentId,
            kind,
            resourceId,
            ActorContext.From(context),
            cancellationToken);
        return Results.NoContent();
    }
}
