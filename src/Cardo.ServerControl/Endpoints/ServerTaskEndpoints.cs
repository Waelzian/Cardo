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

/// <summary>批量命令任务：创建、列表、详情与批量审批。</summary>
public static class ServerTaskEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ServersRead);
    private static readonly string Operate = PermissionPolicies.For(CardoPermissions.ServersOperate);
    private static readonly string Approve = PermissionPolicies.For(CardoPermissions.ServersApprove);

    public static void MapServerTaskEndpoints(this IEndpointRouteBuilder app)
    {
        var tasks = app.MapGroup("/api/servers/tasks");

        tasks.MapGet(string.Empty, ListAsync).RequireAuthorization(Read);
        tasks.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        tasks.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Operate)
            .RequireRateLimiting(ServerRateLimitPolicies.TaskCreate);
        tasks.MapPost("/{id:guid}/approve", ApproveAsync)
            .RequireAuthorization(Approve)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        tasks.MapPost("/{id:guid}/reject", RejectAsync)
            .RequireAuthorization(Approve)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        tasks.MapPost("/{id:guid}/retry-failed", RetryFailedAsync)
            .RequireAuthorization(Operate)
            .RequireRateLimiting(ServerRateLimitPolicies.TaskCreate);
        tasks.MapPost("/{id:guid}/cancel", CancelAsync).RequireAuthorization(Operate);
    }

    private static async Task<IResult> ListAsync(
        int? limit,
        string? cursor,
        ServerTaskService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(limit, cursor, cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        ServerTaskService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        CreateServerTaskRequest request,
        HttpContext context,
        ServerTaskService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.CreateAsync(
            request,
            context.Request.Headers["Idempotency-Key"].ToString(),
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ApproveAsync(
        Guid id,
        HttpContext context,
        ServerTaskService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ApproveAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RejectAsync(
        Guid id,
        ServerCommandDecisionRequest? request,
        HttpContext context,
        ServerTaskService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.RejectAsync(
            id,
            request?.Reason,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RetryFailedAsync(
        Guid id,
        HttpContext context,
        ServerTaskRetryService retries,
        CancellationToken cancellationToken)
        => Results.Ok(await retries.RetryFailedAsync(
            id,
            context.Request.Headers["Idempotency-Key"].ToString(),
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> CancelAsync(
        Guid id,
        HttpContext context,
        ServerTaskService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.CancelAsync(
            id,
            ActorContext.From(context),
            cancellationToken));
}
