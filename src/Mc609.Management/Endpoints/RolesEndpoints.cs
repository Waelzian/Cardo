using System.Security.Claims;
using Mc609.IdP.Models;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class RolesEndpoints
{
    public static void MapRolesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/roles");

        group.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.RolesRead));
        group.MapGet("/permissions", ListPermissionsAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.RolesRead));
        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.RolesRead));
        group.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.RolesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.RolesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.RolesWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(RoleService roles, CancellationToken cancellationToken)
    {
        var items = await roles.ListAsync(cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static IResult ListPermissionsAsync()
        => Results.Ok(RoleService.Catalog.Select(ContractMapper.ToResponse).ToList());

    private static async Task<IResult> GetAsync(
        Guid id,
        RoleService roles,
        CancellationToken cancellationToken)
        => Results.Ok(ContractMapper.ToResponse(await roles.GetAsync(id, cancellationToken)));

    private static async Task<IResult> CreateAsync(
        CreateRoleRequest request,
        RoleService roles,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var role = await roles.CreateAsync(
            request.Name,
            request.Description,
            request.Permissions ?? [],
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(role));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateRoleRequest request,
        RoleService roles,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var role = await roles.UpdateAsync(
            id,
            request.Name,
            request.Description,
            request.Permissions ?? [],
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(role));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        RoleService roles,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await roles.DeleteAsync(
            id,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }
}
