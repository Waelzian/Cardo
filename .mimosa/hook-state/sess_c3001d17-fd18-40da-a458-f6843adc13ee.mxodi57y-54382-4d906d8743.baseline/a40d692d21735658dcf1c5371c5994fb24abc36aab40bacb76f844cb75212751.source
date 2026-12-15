using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Apps.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Apps.Endpoints;

/// <summary>自由部署与「另存为应用商店包」；两者都走统一的修订与下发流程。</summary>
public static class AppFreeformEndpoints
{
    private static readonly string Deploy = PermissionPolicies.For(CardoPermissions.AppsDeploy);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.AppsWrite);

    public static void MapAppFreeformEndpoints(this IEndpointRouteBuilder app)
    {
        var deployments = app.MapGroup("/api/apps/deployments");

        deployments.MapPost("/freeform", CreateFreeformAsync)
            .RequireAuthorization(Deploy)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        deployments.MapPost("/{id:guid}/save-as-package", SaveAsPackageAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> CreateFreeformAsync(
        FreeformDeploymentRequest request,
        HttpContext context,
        FreeformDeploymentService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.CreateAsync(
            request,
            AppActor.From(context),
            cancellationToken));

    private static async Task<IResult> SaveAsPackageAsync(
        Guid id,
        SaveDeploymentAsPackageRequest request,
        HttpContext context,
        FreeformDeploymentService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.SaveAsPackageAsync(
            id,
            request,
            AppActor.From(context),
            cancellationToken));
}
