using System.Security.Claims;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class GroupsEndpoints
{
    public static void MapGroupsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/groups");

        group.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GroupsRead));
        group.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GroupsWrite));
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GroupsWrite));
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GroupsWrite));
        group.MapGet("/{id:guid}/roles", GetRolesAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GroupsRead));
        group.MapPut("/{id:guid}/roles", SetRolesAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.GroupsWrite));
    }

    private static async Task<IResult> ListAsync(GroupService groups, CancellationToken cancellationToken)
    {
        var items = await groups.ListAsync(cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> CreateAsync(
        CreateGroupRequest request,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        var error = Validation.ValidateGroupName(request.Name);
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [error] });
        }

        var group = await groups.CreateAsync(request.Name, request.Description, cancellationToken);
        return Results.Ok(ContractMapper.ToResponse(group));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateGroupRequest request,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        var error = Validation.ValidateGroupName(request.Name);
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [error] });
        }

        var group = await groups.UpdateAsync(id, request.Name, request.Description, cancellationToken);
        return Results.Ok(ContractMapper.ToResponse(group));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        GroupService groups,
        RoleService roles,
        CancellationToken cancellationToken)
    {
        await roles.EnsureNotLastAdminAfterGroupRemovalAsync(id, cancellationToken);
        await groups.DeleteAsync(id, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetRolesAsync(
        Guid id,
        GroupService groups,
        RoleService roles,
        CancellationToken cancellationToken)
    {
        if (await groups.FindAsync(id, cancellationToken) is null)
        {
            return Results.NotFound();
        }

        var items = await roles.GetRolesForGroupAsync(id, cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> SetRolesAsync(
        Guid id,
        SetGroupRolesRequest request,
        GroupService groups,
        RoleService roles,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (await groups.FindAsync(id, cancellationToken) is null)
        {
            return Results.NotFound();
        }

        await roles.SetGroupRolesAsync(
            id,
            request.RoleIds ?? [],
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        var items = await roles.GetRolesForGroupAsync(id, cancellationToken);
        return Results.Ok(items.Select(ContractMapper.ToResponse).ToList());
    }
}
