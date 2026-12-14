using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>OIDC 资源、Scope 与平台内置 Scope 的管理。</summary>
public static class ResourcesAdminEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ResourcesRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.ResourcesWrite);

    public static void MapResourcesAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var resources = app.MapGroup("/api/identity/resources");

        resources.MapGet("", ListAsync).RequireAuthorization(Read);
        resources.MapGet("/platform-scopes", ListPlatformScopesAsync).RequireAuthorization(Read);
        resources.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        resources.MapGet("/{id:guid}/scopes", ListScopesAsync).RequireAuthorization(Read);
        resources.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        resources.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        resources.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        resources.MapPost("/{id:guid}/scopes", CreateScopeAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        var scopes = app.MapGroup("/api/identity/scopes");

        scopes.MapGet("", ListAllScopesAsync).RequireAuthorization(Read);
        scopes.MapPut("/{id:guid}", UpdateScopeAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        scopes.MapDelete("/{id:guid}", DeleteScopeAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        ResourceAdminService resources,
        CancellationToken cancellationToken)
        => Results.Ok((await resources.ListAsync(cancellationToken))
            .Select(OidcAdminContractMapper.ToResponse)
            .ToList());

    private static async Task<IResult> ListPlatformScopesAsync(
        ScopeAdminService scopes,
        CancellationToken cancellationToken)
        => Results.Ok((await scopes.ListPlatformAsync(cancellationToken))
            .Select(OidcAdminContractMapper.ToResponse)
            .ToList());

    private static async Task<IResult> GetAsync(
        Guid id,
        ResourceAdminService resources,
        CancellationToken cancellationToken)
        => Results.Ok(OidcAdminContractMapper.ToResponse(
            await resources.GetAsync(id, cancellationToken)));

    private static async Task<IResult> ListScopesAsync(
        Guid id,
        ScopeAdminService scopes,
        CancellationToken cancellationToken)
        => Results.Ok((await scopes.ListForResourceAsync(id, cancellationToken))
            .Select(OidcAdminContractMapper.ToResponse)
            .ToList());

    private static async Task<IResult> CreateAsync(
        CreateResourceRequest request,
        ResourceAdminService resources,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var resource = await resources.CreateAsync(
            new CreateResourceInput(
                request.Identifier,
                request.DisplayName,
                request.Description,
                request.Enabled,
                request.AccessTokenLifetimeSeconds,
                request.IncludeEmailClaim,
                request.IncludeGroupsClaim),
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(OidcAdminContractMapper.ToResponse(resource));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateResourceRequest request,
        ResourceAdminService resources,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var resource = await resources.UpdateAsync(
            id,
            new UpdateResourceInput(
                request.DisplayName,
                request.Description,
                request.Enabled,
                request.AccessTokenLifetimeSeconds,
                request.IncludeEmailClaim,
                request.IncludeGroupsClaim),
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(OidcAdminContractMapper.ToResponse(resource));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ResourceAdminService resources,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await resources.DeleteAsync(
            id,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> CreateScopeAsync(
        Guid id,
        CreateScopeRequest request,
        ScopeAdminService scopes,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var scope = await scopes.CreateAsync(
            id,
            new CreateScopeInput(request.Name, request.DisplayName, request.Description),
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(OidcAdminContractMapper.ToResponse(scope));
    }

    private static async Task<IResult> ListAllScopesAsync(
        ScopeAdminService scopes,
        CancellationToken cancellationToken)
        => Results.Ok((await scopes.ListAllAsync(cancellationToken))
            .Select(OidcAdminContractMapper.ToResponse)
            .ToList());

    private static async Task<IResult> UpdateScopeAsync(
        Guid id,
        UpdateScopeRequest request,
        ScopeAdminService scopes,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var scope = await scopes.UpdateAsync(
            id,
            new UpdateScopeInput(request.DisplayName, request.Description),
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(OidcAdminContractMapper.ToResponse(scope));
    }

    private static async Task<IResult> DeleteScopeAsync(
        Guid id,
        ScopeAdminService scopes,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await scopes.DeleteAsync(
            id,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }
}
