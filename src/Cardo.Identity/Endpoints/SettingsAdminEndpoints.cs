using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Infrastructure;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Identity.Services;
using Cardo.Platform;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>平台、安全与 OIDC 设置，邮件测试与平台信息。</summary>
public static class SettingsAdminEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.PlatformSettingsRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.PlatformSettingsWrite);
    private static readonly string InfoRead = PermissionPolicies.For(CardoPermissions.PlatformRead);

    public static void MapSettingsAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity/settings");

        group.MapGet("/platform", GetPlatformAsync).RequireAuthorization(Read);
        group.MapPut("/platform", UpdatePlatformAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/email/test", SendTestEmailAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        group.MapGet("/security", GetSecurityAsync).RequireAuthorization(Read);
        group.MapPut("/security", UpdateSecurityAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        group.MapGet("/oidc", GetOidcAsync).RequireAuthorization(Read);
        group.MapPut("/oidc", UpdateOidcAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        group.MapGet("/info", GetInfoAsync).RequireAuthorization(InfoRead);
    }

    private static async Task<IResult> GetPlatformAsync(
        PlatformSettingsStore store,
        CancellationToken cancellationToken)
        => Results.Ok(SettingsAdminService.ToResponse(await store.GetAsync(cancellationToken)));

    private static async Task<IResult> UpdatePlatformAsync(
        UpdatePlatformSettingsRequest request,
        SettingsAdminService settings,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var errors = IdentityValidation.ValidatePlatformSettings(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var response = await settings.UpdatePlatformAsync(
            request,
            principal.GetUserId(),
            principal.Identity?.Name,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(response);
    }

    private static async Task<IResult> SendTestEmailAsync(
        TestEmailRequest request,
        SettingsAdminService settings,
        CancellationToken cancellationToken)
    {
        var error = IdentityValidation.ValidateOptionalEmail(request.To);
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["to"] = [error],
            });
        }

        return Results.Ok(await settings.SendTestEmailAsync(request.To, cancellationToken));
    }

    private static async Task<IResult> GetSecurityAsync(
        PlatformSettingsStore store,
        CancellationToken cancellationToken)
        => Results.Ok(SettingsAdminService.ToResponse(
            (await store.GetAsync(cancellationToken)).Security));

    private static async Task<IResult> UpdateSecurityAsync(
        UpdateSecuritySettingsRequest request,
        SettingsAdminService settings,
        PlatformSettingsStore store,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);
        var errors = SettingsValidation.ValidateSecurity(request, snapshot);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var response = await settings.UpdateSecurityAsync(
            request,
            principal.GetUserId(),
            principal.Identity?.Name,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(response);
    }

    private static async Task<IResult> GetOidcAsync(
        PlatformSettingsStore store,
        CancellationToken cancellationToken)
        => Results.Ok(SettingsAdminService.ToResponse(
            (await store.GetAsync(cancellationToken)).Oidc));

    private static async Task<IResult> UpdateOidcAsync(
        UpdateOidcSettingsRequest request,
        SettingsAdminService settings,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var errors = SettingsValidation.ValidateOidc(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var response = await settings.UpdateOidcAsync(
            request,
            principal.GetUserId(),
            principal.Identity?.Name,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(response);
    }

    private static async Task<IResult> GetInfoAsync(
        SettingsAdminService settings,
        CancellationToken cancellationToken)
        => Results.Ok(await settings.GetInfoAsync(cancellationToken));
}
