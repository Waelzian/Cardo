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

/// <summary>角色与权限目录管理。</summary>
public static class RolesAdminEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.RolesRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.RolesWrite);

    public static void MapRolesAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity/roles");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/permissions", ListPermissionsAsync).RequireAuthorization(Read);
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        RoleService roles,
        CancellationToken cancellationToken)
        => Results.Ok((await roles.ListAsync(cancellationToken)).Select(ToResponse).ToList());

    private static IResult ListPermissionsAsync()
        => Results.Ok(RoleService.Catalog
            .Select(x => new PermissionResponse(x.Value, x.Group, x.DisplayName, x.Description))
            .ToList());

    private static async Task<IResult> GetAsync(
        Guid id,
        RoleService roles,
        CancellationToken cancellationToken)
        => Results.Ok(ToResponse(await roles.GetAsync(id, cancellationToken)));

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
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ToResponse(role));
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
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ToResponse(role));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        RoleService roles,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await roles.DeleteAsync(
            id,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }

    private static RoleResponse ToResponse(RoleInfo role)
        => new(
            role.Id,
            role.Name,
            role.Description,
            role.IsBuiltin,
            role.Permissions,
            role.UserCount,
            role.GroupCount,
            role.CreatedAt);
}
