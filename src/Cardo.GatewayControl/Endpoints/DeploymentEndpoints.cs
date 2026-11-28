using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class DeploymentEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);
    private static readonly string Publish = PermissionPolicies.For(CardoPermissions.GatewayPublish);

    public static void MapDeploymentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/environments/{envId:guid}/deployments", ListAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/environments/{envId:guid}/deployments", CreateAsync)
            .RequireAuthorization(Write);

        var deployments = app.MapGroup("/api/gateway/deployments");
        deployments.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        deployments.MapPut("/{id:guid}", UpdateAsync).RequireAuthorization(Write);
        deployments.MapDelete("/{id:guid}", OfflineAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        deployments.MapPost("/{id:guid}/offline", OfflineAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        deployments.MapPut("/{id:guid}/credentials", UpdateCredentialsAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        // 探测会写健康状态与插件目录，按写操作要求 gateway.write。
        deployments.MapPost("/{id:guid}/probe", ProbeAsync).RequireAuthorization(Write);
        deployments.MapPost("/{id:guid}/clone", CloneAsync).RequireAuthorization(Write);
        deployments.MapPut("/{id:guid}/identity-mode", UpdateIdentityModeAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

    private static async Task<IResult> ListAsync(
        Guid envId,
        int? page,
        int? pageSize,
        string? search,
        DeploymentService deployments,
        CancellationToken cancellationToken)
        => Results.Ok(await deployments.ListAsync(
            envId,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        DeploymentService deployments,
        CancellationToken cancellationToken)
        => Results.Ok(await deployments.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid envId,
        CreateDeploymentRequest request,
        HttpContext context,
        DeploymentService deployments,
        CancellationToken cancellationToken)
        => Results.Ok(await deployments.CreateAsync(
            envId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateDeploymentRequest request,
        HttpContext context,
        DeploymentService deployments,
        CancellationToken cancellationToken)
        => Results.Ok(await deployments.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> OfflineAsync(
        Guid id,
        HttpContext context,
        DeploymentOfflineService offline,
        CancellationToken cancellationToken)
    {
        await offline.OfflineAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> UpdateCredentialsAsync(
        Guid id,
        UpdateCredentialsRequest request,
        HttpContext context,
        DeploymentService deployments,
        CancellationToken cancellationToken)
        => Results.Ok(await deployments.UpdateCredentialsAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ProbeAsync(
        Guid id,
        DeploymentService deployments,
        CancellationToken cancellationToken)
        => Results.Ok(await deployments.ProbeAsync(id, cancellationToken));

    private static async Task<IResult> CloneAsync(
        Guid id,
        CloneRequest request,
        HttpContext context,
        CloneService clones,
        CancellationToken cancellationToken)
        => Results.Ok(await clones.CloneAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UpdateIdentityModeAsync(
        Guid id,
        UpdateIdentityModeRequest request,
        HttpContext context,
        IdentityModeService identityModes,
        CancellationToken cancellationToken)
        => Results.Ok(await identityModes.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));
}
