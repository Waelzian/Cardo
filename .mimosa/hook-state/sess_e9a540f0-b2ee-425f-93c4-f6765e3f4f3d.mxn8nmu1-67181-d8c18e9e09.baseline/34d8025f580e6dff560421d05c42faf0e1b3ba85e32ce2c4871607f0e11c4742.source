using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class NativeResourceEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapNativeResourceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/native-resources");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/{kind}/{resourceId}", GetAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/import", ImportAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/settings", UpdateSettingsAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{kind}/{resourceId}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{kind}/{resourceId}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        NativeResourceService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(deploymentId, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        NativeResourceService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetAsync(deploymentId, kind, resourceId, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        CreateNativeResourceRequest request,
        HttpContext context,
        NativeResourceService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.CreateAsync(
            deploymentId,
            request ?? new CreateNativeResourceRequest(string.Empty, string.Empty, null, null, null),
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        UpdateNativeResourceRequest request,
        HttpContext context,
        NativeResourceService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.UpdateAsync(
            deploymentId,
            kind,
            resourceId,
            request ?? new UpdateNativeResourceRequest(null, null, null, null),
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        HttpContext context,
        NativeResourceService service,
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

    private static async Task<IResult> ImportAsync(
        Guid deploymentId,
        ImportNativeResourceRequest request,
        HttpContext context,
        NativeResourceService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ImportAsync(
            deploymentId,
            request ?? new ImportNativeResourceRequest(string.Empty, string.Empty),
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateSettingsAsync(
        Guid deploymentId,
        NativeResourceSettingsRequest request,
        HttpContext context,
        NativeResourceSettingsService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.UpdateAsync(
            deploymentId,
            request ?? new NativeResourceSettingsRequest(false, null),
            ActorContext.From(context),
            cancellationToken));
}
