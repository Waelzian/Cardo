using System.Security.Claims;
using System.Text.Json;
using Mc609.Gateway.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

/// <summary>
/// 变更集、发布与回滚。查看要 gateway.read；发布与回滚要求 gateway.write +
/// gateway.publish 并做 mfa 级 step-up。
/// </summary>
public static class GatewayPublishEndpoints
{
    public static void MapGatewayPublishEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/changeset", ChangesetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayRead));

        app.MapPost("/api/gateway/publish", PublishAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayPublish))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        app.MapGet("/api/gateway/publishes", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayRead));

        app.MapGet("/api/gateway/publishes/{id:guid}", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayRead));

        app.MapPost("/api/gateway/publishes/{id:guid}/rollback", RollbackAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayWrite))
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GatewayPublish))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ChangesetAsync(
        GatewayChangesetService changesets,
        CancellationToken cancellationToken)
        => Results.Ok(GatewayPublishContractMapper.ToResponse(
            await changesets.BuildAsync(cancellationToken)));

    private static async Task<IResult> PublishAsync(
        GatewayPublishRequest? request,
        GatewayPublishService publishes,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var outcome = await publishes.PublishAsync(
            request?.Note,
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(GatewayPublishContractMapper.ToResponse(outcome));
    }

    private static async Task<IResult> ListAsync(
        GatewayPublishService publishes,
        CancellationToken cancellationToken)
    {
        var items = await publishes.ListAsync(cancellationToken);
        return Results.Ok(items
            .Select(item => GatewayPublishContractMapper.ToResponse(item.Record))
            .ToList());
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        GatewayPublishService publishes,
        CancellationToken cancellationToken)
        => Results.Ok(GatewayPublishContractMapper.ToResponse(
            await publishes.GetDetailAsync(id, cancellationToken)));

    private static async Task<IResult> RollbackAsync(
        Guid id,
        GatewayPublishRequest? request,
        GatewayPublishService publishes,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var outcome = await publishes.RollbackAsync(
            id,
            request?.Note,
            GatewayRequestActor.From(principal, httpContext),
            cancellationToken);

        return Results.Ok(GatewayPublishContractMapper.ToResponse(outcome));
    }
}
