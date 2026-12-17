using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>服务器运维控制：库存、容器日志、受控命令与双人审批。</summary>
public static class ServerOpsEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ServersRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.ServersWrite);
    private static readonly string Operate = PermissionPolicies.For(CardoPermissions.ServersOperate);
    private static readonly string Approve = PermissionPolicies.For(CardoPermissions.ServersApprove);

    public static void MapServerOpsEndpoints(this IEndpointRouteBuilder app)
    {
        var servers = app.MapGroup("/api/servers");

        servers.MapGet("/{id:guid}/inventory", GetInventoryAsync).RequireAuthorization(Read);
        servers.MapPost("/{id:guid}/inventory/refresh", RefreshInventoryAsync).RequireAuthorization(Operate);
        servers.MapGet("/{id:guid}/containers/{containerId}/logs", GetContainerLogsAsync)
            .RequireAuthorization(Read);

        servers.MapGet("/{id:guid}/commands", ListCommandsAsync).RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/commands/{commandId:guid}", GetCommandAsync).RequireAuthorization(Read);
        servers.MapPost("/{id:guid}/commands", CreateCommandAsync)
            .RequireAuthorization(Operate)
            .RequireRateLimiting(ServerRateLimitPolicies.CommandCreate);
        servers.MapPost("/{id:guid}/commands/{commandId:guid}/approve", ApproveCommandAsync)
            .RequireAuthorization(Approve)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/commands/{commandId:guid}/reject", RejectCommandAsync)
            .RequireAuthorization(Approve)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/commands/{commandId:guid}/cancel", CancelCommandAsync)
            .RequireAuthorization(Operate);
        servers.MapDelete("/{id:guid}/commands/{commandId:guid}", DeleteCommandAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetInventoryAsync(
        Guid id,
        ServerInventoryService inventory,
        CancellationToken cancellationToken)
        => Results.Ok(await inventory.GetAsync(id, cancellationToken));

    private static async Task<IResult> RefreshInventoryAsync(
        Guid id,
        HttpContext context,
        ServerInventoryService inventory,
        CancellationToken cancellationToken)
        => Results.Accepted(value: await inventory.RefreshAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> GetContainerLogsAsync(
        Guid id,
        string containerId,
        int? tail,
        HttpContext context,
        ServerContainerLogService logs,
        CancellationToken cancellationToken)
        => Results.Ok(await logs.ReadAsync(
            id,
            containerId,
            tail,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ListCommandsAsync(
        Guid id,
        int? limit,
        string? cursor,
        string? status,
        DateTimeOffset? since,
        DateTimeOffset? until,
        ServerCommandService commands,
        CancellationToken cancellationToken)
        => Results.Ok(await commands.ListAsync(
            id,
            limit,
            cursor,
            status,
            since,
            until,
            cancellationToken));

    private static async Task<IResult> GetCommandAsync(
        Guid id,
        Guid commandId,
        HttpContext context,
        ServerCommandService commands,
        CancellationToken cancellationToken)
        => Results.Ok(await commands.GetAsync(
            id,
            commandId,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> CreateCommandAsync(
        Guid id,
        CreateServerCommandRequest request,
        HttpContext context,
        ServerCommandService commands,
        CancellationToken cancellationToken)
        => Results.Ok(await commands.CreateAsync(
            id,
            request,
            context.Request.Headers["Idempotency-Key"].ToString(),
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ApproveCommandAsync(
        Guid id,
        Guid commandId,
        ServerCommandDecisionRequest? request,
        HttpContext context,
        ServerCommandService commands,
        CancellationToken cancellationToken)
        => Results.Ok(await commands.ApproveAsync(
            id,
            commandId,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RejectCommandAsync(
        Guid id,
        Guid commandId,
        ServerCommandDecisionRequest? request,
        HttpContext context,
        ServerCommandService commands,
        CancellationToken cancellationToken)
        => Results.Ok(await commands.RejectAsync(
            id,
            commandId,
            request?.Reason,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> CancelCommandAsync(
        Guid id,
        Guid commandId,
        HttpContext context,
        ServerCommandService commands,
        CancellationToken cancellationToken)
        => Results.Ok(await commands.CancelAsync(
            id,
            commandId,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> DeleteCommandAsync(
        Guid id,
        Guid commandId,
        HttpContext context,
        ServerLedgerCleanupService cleanup,
        CancellationToken cancellationToken)
    {
        await cleanup.DeleteCommandAsync(
            id,
            commandId,
            ActorContext.From(context),
            cancellationToken);
        return Results.NoContent();
    }
}
