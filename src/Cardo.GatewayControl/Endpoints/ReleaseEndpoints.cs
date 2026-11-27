using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class ReleaseEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);
    private static readonly string Publish = PermissionPolicies.For(CardoPermissions.GatewayPublish);

    public static void MapReleaseEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/releases");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/{releaseId:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPost("/precheck", PrecheckAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        group.MapPost("/{releaseId:guid}/rollback", RollbackAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        group.MapPost("/{releaseId:guid}/cancel", CancelAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        group.MapPost("/{releaseId:guid}/retry", RetryAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        group.MapPost("/{releaseId:guid}/finalize", FinalizeAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        int? page,
        int? pageSize,
        string? search,
        ReleaseService releases,
        CancellationToken cancellationToken)
        => Results.Ok(await releases.ListAsync(
            deploymentId,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        Guid releaseId,
        ReleaseService releases,
        CancellationToken cancellationToken)
    {
        var detail = await releases.GetAsync(releaseId, cancellationToken);

        if (detail.Summary.DeploymentId != deploymentId)
        {
            return Results.NotFound(new { code = "not_found", message = "发布不存在。" });
        }

        return Results.Ok(detail);
    }

    private static async Task<IResult> PrecheckAsync(
        Guid deploymentId,
        ReleaseService releases,
        CancellationToken cancellationToken)
        => Results.Ok(await releases.PrecheckAsync(deploymentId, cancellationToken));

    private static async Task<IResult> CreateAsync(
        Guid deploymentId,
        CreateReleaseRequest request,
        HttpContext context,
        ReleaseService releases,
        CancellationToken cancellationToken)
        => Results.Accepted(
            $"/api/gateway/deployments/{deploymentId}/releases",
            await releases.CreateAsync(
                deploymentId,
                request,
                ActorContext.From(context),
                cancellationToken));

    private static async Task<IResult> RollbackAsync(
        Guid deploymentId,
        Guid releaseId,
        RollbackRequest request,
        HttpContext context,
        ReleaseService releases,
        CancellationToken cancellationToken)
        => Results.Accepted(
            $"/api/gateway/deployments/{deploymentId}/releases",
            await releases.RollbackAsync(
                deploymentId,
                releaseId,
                request,
                ActorContext.From(context),
                cancellationToken));

    private static async Task<IResult> CancelAsync(
        Guid deploymentId,
        Guid releaseId,
        HttpContext context,
        ReleaseService releases,
        CancellationToken cancellationToken)
        => Results.Ok(await releases.CancelAsync(
            deploymentId,
            releaseId,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RetryAsync(
        Guid deploymentId,
        Guid releaseId,
        RetryReleaseRequest request,
        HttpContext context,
        ReleaseService releases,
        CancellationToken cancellationToken)
        => Results.Accepted(
            $"/api/gateway/deployments/{deploymentId}/releases",
            await releases.RetryAsync(
                deploymentId,
                releaseId,
                request,
                ActorContext.From(context),
                cancellationToken));

    private static async Task<IResult> FinalizeAsync(
        Guid deploymentId,
        Guid releaseId,
        HttpContext context,
        ReleaseService releases,
        CancellationToken cancellationToken)
        => Results.Ok(await releases.FinalizeAsync(
            deploymentId,
            releaseId,
            ActorContext.From(context),
            cancellationToken));
}
