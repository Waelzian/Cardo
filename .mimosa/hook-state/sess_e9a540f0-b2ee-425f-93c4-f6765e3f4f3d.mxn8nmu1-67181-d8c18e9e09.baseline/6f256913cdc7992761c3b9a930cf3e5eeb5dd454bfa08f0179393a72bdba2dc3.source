using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class StreamProfileEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapStreamProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/stream-profile");

        group.MapGet("", GetAsync).RequireAuthorization(Read);
        group.MapPut("", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/apply", ApplyAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/rollback", RollbackAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/import", ImportAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapGet("/bundle", DownloadBundleAsync).RequireAuthorization(Read);
    }

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        StreamProfileService profiles,
        CancellationToken cancellationToken)
        => Results.Ok(await profiles.GetAsync(deploymentId, cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid deploymentId,
        StreamProfileUpdateRequest request,
        HttpContext context,
        StreamProfileService profiles,
        CancellationToken cancellationToken)
        => Results.Ok(await profiles.UpdateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ApplyAsync(
        Guid deploymentId,
        HttpContext context,
        StreamProfileService profiles,
        CancellationToken cancellationToken)
        => Results.Ok(await profiles.ApplyAsync(
            deploymentId,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RollbackAsync(
        Guid deploymentId,
        HttpContext context,
        StreamProfileService profiles,
        CancellationToken cancellationToken)
        => Results.Ok(await profiles.RollbackAsync(
            deploymentId,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DownloadBundleAsync(
        Guid deploymentId,
        PluginBundleService bundles,
        CancellationToken cancellationToken)
    {
        var (bundle, fileName) = await bundles.BuildStreamBundleAsync(deploymentId, cancellationToken);
        return Results.File(bundle, "application/gzip", fileName);
    }

    private static async Task<IResult> ImportAsync(
        Guid deploymentId,
        HttpContext context,
        StreamProfileService profiles,
        CancellationToken cancellationToken)
        => Results.Ok(await profiles.ImportAsync(
            deploymentId,
            ActorContext.From(context),
            cancellationToken));
}
