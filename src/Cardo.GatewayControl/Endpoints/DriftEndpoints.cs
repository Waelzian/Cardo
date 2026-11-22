using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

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
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/reconcile-runs", ListRunsAsync)
            .RequireAuthorization(Read);
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/reconcile", ReconcileAsync)
            .RequireAuthorization(Write, Publish)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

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
