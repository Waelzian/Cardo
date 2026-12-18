using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Apps.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Apps.Endpoints;

/// <summary>应用部署、放置候选、生命周期操作与审批。</summary>
public static class AppDeploymentEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.AppsRead);
    private static readonly string Deploy = PermissionPolicies.For(CardoPermissions.AppsDeploy);
    private static readonly string Approve = PermissionPolicies.For(CardoPermissions.AppsApprove);

    public static void MapAppDeploymentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/apps/placement-nodes", ListPlacementAsync).RequireAuthorization(Read);

        var deployments = app.MapGroup("/api/apps/deployments");
        deployments.MapGet(string.Empty, ListAsync).RequireAuthorization(Read);
        deployments.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        deployments.MapGet("/{id:guid}/operations", ListOperationsAsync).RequireAuthorization(Read);
        deployments.MapPost(string.Empty, CreateAsync)
            .RequireAuthorization(Deploy)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        deployments.MapPost("/{id:guid}/operations", RequestOperationAsync)
            .RequireAuthorization(Deploy)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        deployments.MapPost("/{id:guid}/check", CheckAsync).RequireAuthorization(Deploy);

        var operations = app.MapGroup("/api/apps/operations");
        operations.MapPost("/{id:guid}/approve", ApproveAsync)
            .RequireAuthorization(Approve)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        operations.MapPost("/{id:guid}/reject", RejectAsync)
            .RequireAuthorization(Approve)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        operations.MapPost("/{id:guid}/cancel", CancelAsync)
            .RequireAuthorization(Deploy)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListPlacementAsync(
        string? tags,
        string? arch,
        string? runtime,
        AppPlacementService service,
        CancellationToken cancellationToken)
    {
        var parsed = SplitCsv(tags);
        var parsedArch = SplitCsv(arch);
        return Results.Ok(await service.ListAsync(
            parsed,
            string.IsNullOrWhiteSpace(runtime) ? "container" : runtime,
            parsedArch.Count == 0 ? null : parsedArch,
            cancellationToken));
    }

    private static IReadOnlyList<string> SplitCsv(string? value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static async Task<IResult> ListAsync(
        Guid? nodeId,
        string? status,
        string? search,
        int? page,
        int? pageSize,
        AppDeploymentService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(
            nodeId,
            status,
            search,
            page ?? 1,
            pageSize ?? 25,
            cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        AppDeploymentService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetAsync(id, cancellationToken));

    private static async Task<IResult> ListOperationsAsync(
        Guid id,
        AppDeploymentService service,
        CancellationToken cancellationToken)
    {
        var detail = await service.GetAsync(id, cancellationToken);
        return Results.Ok(detail.Operations);
    }

    private static async Task<IResult> CreateAsync(
        CreateAppDeploymentRequest request,
        HttpContext context,
        AppDeploymentService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.CreateAsync(
            request,
            AppActor.From(context),
            cancellationToken));

    private static async Task<IResult> RequestOperationAsync(
        Guid id,
        AppDeploymentOperationRequest request,
        HttpContext context,
        AppDeploymentOperationsService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.RequestAsync(
            id,
            request,
            AppActor.From(context),
            cancellationToken));

    private static async Task<IResult> ApproveAsync(
        Guid id,
        HttpContext context,
        AppDeploymentOperationsService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ApproveAsync(
            id,
            AppActor.From(context),
            cancellationToken));

    private static async Task<IResult> RejectAsync(
        Guid id,
        HttpContext context,
        AppDeploymentOperationsService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.RejectAsync(
            id,
            AppActor.From(context),
            cancellationToken));

    private static async Task<IResult> CancelAsync(
        Guid id,
        HttpContext context,
        AppDeploymentOperationsService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.CancelAsync(
            id,
            AppActor.From(context),
            cancellationToken));

    private static async Task<IResult> CheckAsync(
        Guid id,
        HttpContext context,
        AppDeploymentService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.CheckAsync(
            id,
            AppActor.From(context),
            cancellationToken));
}
