using System.Security.Claims;
using Mc609.IdP.Models;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Management.Services;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class ResourcesEndpoints
{
    public static void MapResourcesEndpoints(this IEndpointRouteBuilder app)
    {
        var resources = app.MapGroup("/api/resources");

        resources.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesRead));
        resources.MapGet("/platform-scopes", ListPlatformScopesAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesRead));
        resources.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesRead));
        resources.MapGet("/{id:guid}/scopes", ListScopesAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesRead));
        resources.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        resources.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        resources.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        resources.MapPost("/{id:guid}/scopes", CreateScopeAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        var scopes = app.MapGroup("/api/scopes");
        scopes.MapGet("", ListAllScopesAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesRead));
        scopes.MapPut("/{id:guid}", UpdateScopeAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        scopes.MapDelete("/{id:guid}", DeleteScopeAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.ResourcesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        ResourceAdminService resources,
        CancellationToken cancellationToken)
    {
        var items = await resources.ListAsync(cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> ListPlatformScopesAsync(
        ScopeAdminService scopes,
        CancellationToken cancellationToken)
    {
        var items = await scopes.ListPlatformAsync(cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> ListAllScopesAsync(
        ScopeAdminService scopes,
        CancellationToken cancellationToken)
    {
        var items = await scopes.ListAllAsync(cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        ResourceAdminService resources,
        CancellationToken cancellationToken)
        => Results.Ok(ContractMapper.ToResponse(await resources.GetAsync(id, cancellationToken)));

    private static async Task<IResult> ListScopesAsync(
        Guid id,
        ScopeAdminService scopes,
        CancellationToken cancellationToken)
    {
        var items = await scopes.ListForResourceAsync(id, cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> CreateAsync(
        CreateResourceRequest request,
        ResourceAdminService resources,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var input = new CreateResourceInput(
            request.Identifier,
            request.DisplayName,
            request.Description,
            request.Enabled,
            request.AccessTokenLifetimeSeconds,
            request.IncludeEmailClaim,
            request.IncludeGroupsClaim);

        var detail = await resources.CreateAsync(
            input,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateResourceRequest request,
        ResourceAdminService resources,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var input = new UpdateResourceInput(
            request.DisplayName,
            request.Description,
            request.Enabled,
            request.AccessTokenLifetimeSeconds,
            request.IncludeEmailClaim,
            request.IncludeGroupsClaim);

        var detail = await resources.UpdateAsync(
            id,
            input,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ResourceAdminService resources,
        GatewayResourceProtection gatewayProtection,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await gatewayProtection.EnsureResourceNotReferencedAsync(id, cancellationToken);

        await resources.DeleteAsync(
            id,
            principal.GetUserId() ?? Guid.Empty,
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
        var input = new CreateScopeInput(request.Name, request.DisplayName, request.Description);
        var scope = await scopes.CreateAsync(
            id,
            input,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(scope));
    }

    private static async Task<IResult> UpdateScopeAsync(
        Guid id,
        UpdateScopeRequest request,
        ScopeAdminService scopes,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var input = new UpdateScopeInput(request.DisplayName, request.Description);
        var scope = await scopes.UpdateAsync(
            id,
            input,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(scope));
    }

    private static async Task<IResult> DeleteScopeAsync(
        Guid id,
        ScopeAdminService scopes,
        GatewayResourceProtection gatewayProtection,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await gatewayProtection.EnsureScopeNotReferencedAsync(id, cancellationToken);

        await scopes.DeleteAsync(
            id,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }
}
