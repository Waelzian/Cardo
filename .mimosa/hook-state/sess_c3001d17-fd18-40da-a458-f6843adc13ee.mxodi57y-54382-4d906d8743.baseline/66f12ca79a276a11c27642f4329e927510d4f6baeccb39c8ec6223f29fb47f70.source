using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class PluginInstallationEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapPluginInstallationEndpoints(this IEndpointRouteBuilder app)
    {
        var deployments = app.MapGroup("/api/gateway/deployments/{deploymentId:guid}/plugin-installations");
        deployments.MapGet("", ListAsync).RequireAuthorization(Read);
        deployments.MapPost("", InstallAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        deployments.MapPost("/uninstall", UninstallAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        deployments.MapGet("/settings", GetSettingsAsync).RequireAuthorization(Read);
        deployments.MapPut("/settings", UpdateSettingsAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        var operations = app.MapGroup("/api/gateway/plugin-installations");
        operations.MapPost("/{id:guid}/rollback", RollbackAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        operations.MapPost("/{id:guid}/verify", VerifyAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        operations.MapPost("/{id:guid}/retry", RetryAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        operations.MapGet("/{id:guid}/steps", StepsAsync).RequireAuthorization(Read);
    }

    private static async Task<IResult> ListAsync(
        Guid deploymentId,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.ListAsync(deploymentId, cancellationToken));

    private static async Task<IResult> InstallAsync(
        Guid deploymentId,
        PluginInstallRequest request,
        HttpContext context,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.RequestInstallAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> UninstallAsync(
        Guid deploymentId,
        PluginUninstallRequest request,
        HttpContext context,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.RequestUninstallAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> GetSettingsAsync(
        Guid deploymentId,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.GetSettingsAsync(deploymentId, cancellationToken));

    private static async Task<IResult> UpdateSettingsAsync(
        Guid deploymentId,
        PluginInstallationSettingsRequest request,
        HttpContext context,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.UpdateSettingsAsync(
            deploymentId,
            request.Enabled,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RollbackAsync(
        Guid id,
        HttpContext context,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.RequestRollbackAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> VerifyAsync(
        Guid id,
        HttpContext context,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.RequestVerifyAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> RetryAsync(
        Guid id,
        HttpContext context,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.RetryAsync(
            id,
            ActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> StepsAsync(
        Guid id,
        PluginInstallationService installations,
        CancellationToken cancellationToken)
        => Results.Ok(await installations.GetStepsAsync(id, cancellationToken));
}
