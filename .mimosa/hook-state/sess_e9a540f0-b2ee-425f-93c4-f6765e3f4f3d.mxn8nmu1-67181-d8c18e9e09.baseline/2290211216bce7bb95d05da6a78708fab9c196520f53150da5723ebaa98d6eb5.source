using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Endpoints;

public static class DriftEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);
    private static readonly string Publish = PermissionPolicies.For(CardoPermissions.GatewayPublish);

    public static void MapDriftEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/drift", ListAsync)
            .RequireAuthorization(Read);
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/drift/{reportId:guid}", GetAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/drift/check", CheckAsync)
            .RequireAuthorization(Write);
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/reconcile-runs", ListRunsAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/reconcile", ReconcileAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);

        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/drift/dispositions", ListDispositionsAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/drift/dispositions", CreateDispositionAsync)
            .RequireAuthorization(Write);
        app.MapDelete(
                "/api/gateway/deployments/{deploymentId:guid}/drift/dispositions/{dispositionId:guid}",
                RevokeDispositionAsync)
            .RequireAuthorization(Write);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/drift/fix", FixAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

    private static async Task<IResult> ListDispositionsAsync(
        Guid deploymentId,
        bool? active,
        DriftDispositionService dispositions,
        CancellationToken cancellationToken)
        => Results.Ok(await dispositions.ListAsync(deploymentId, active, cancellationToken));

    private static async Task<IResult> CreateDispositionAsync(
        Guid deploymentId,
        CreateDriftDispositionRequest request,
        HttpContext context,
        DriftDispositionService dispositions,
        CancellationToken cancellationToken)
        => Results.Ok(await dispositions.CreateAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RevokeDispositionAsync(
        Guid deploymentId,
        Guid dispositionId,
        HttpContext context,
        DriftDispositionService dispositions,
        CancellationToken cancellationToken)
        => Results.Ok(await dispositions.RevokeAsync(
            deploymentId,
            dispositionId,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> FixAsync(
        Guid deploymentId,
        FixDriftItemRequest request,
        HttpContext context,
        DriftDispositionService dispositions,
        CancellationToken cancellationToken)
        => Results.Ok(await dispositions.FixAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        int? page,
        int? pageSize,
        DriftService drift,
        CancellationToken cancellationToken)
        => Results.Ok(await drift.ListAsync(
            deploymentId,
            new PageQuery(page ?? 1, pageSize ?? 25),
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid deploymentId,
        Guid reportId,
        DriftService drift,
        CancellationToken cancellationToken)
        => Results.Ok(await drift.GetAsync(deploymentId, reportId, cancellationToken));

    private static async Task<IResult> CheckAsync(
        Guid deploymentId,
        DriftService drift,
        ILogger<DriftService> logger,
        CancellationToken cancellationToken)
    {
        try
        {
            return Results.Ok(await drift.CheckAsync(deploymentId, cancellationToken));
        }
        catch (Exception ex) when (ex is not BusinessErrorException)
        {
            logger.LogError(ex, "手动漂移检查失败：{DeploymentId}", deploymentId);
            throw;
        }
    }

    private static async Task<IResult> ListRunsAsync(
        Guid deploymentId,
        int? page,
        int? pageSize,
        ReconcileService reconcile,
        CancellationToken cancellationToken)
        => Results.Ok(await reconcile.ListAsync(
            deploymentId,
            new PageQuery(page ?? 1, pageSize ?? 25),
            cancellationToken));

    private static async Task<IResult> ReconcileAsync(
        Guid deploymentId,
        HttpContext context,
        ReconcileService reconcile,
        CancellationToken cancellationToken)
        => Results.Ok(await reconcile.ReconcileAsync(
            deploymentId,
            ActorContext.From(context),
            cancellationToken));
}
