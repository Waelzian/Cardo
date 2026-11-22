using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Infrastructure;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>用户组管理与组角色分配。</summary>
public static class GroupsAdminEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GroupsRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GroupsWrite);

    public static void MapGroupsAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity/groups");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapGet("/{id:guid}/roles", GetRolesAsync).RequireAuthorization(Read);
        group.MapPut("/{id:guid}/roles", SetRolesAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        GroupService groups,
        CancellationToken cancellationToken)
        => Results.Ok((await groups.ListAsync(cancellationToken)).Select(ToResponse).ToList());

    private static async Task<IResult> CreateAsync(
        CreateGroupRequest request,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        var error = IdentityValidation.ValidateGroupName(request.Name);
        if (error is not null)
        {
            return Validation("name", error);
        }

        var group = await groups.CreateAsync(request.Name, request.Description, cancellationToken);
        return Results.Ok(ToResponse(group));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateGroupRequest request,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        var error = IdentityValidation.ValidateGroupName(request.Name);
        if (error is not null)
        {
            return Validation("name", error);
        }

        var group = await groups.UpdateAsync(id, request.Name, request.Description, cancellationToken);
        return Results.Ok(ToResponse(group));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        await groups.DeleteAsync(id, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetRolesAsync(
        Guid id,
        RoleService roles,
        CancellationToken cancellationToken)
    {
        var rows = await roles.GetRolesForGroupAsync(id, cancellationToken);
        return Results.Ok(rows.Select(AccountContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> SetRolesAsync(
        Guid id,
        SetGroupRolesRequest request,
        RoleService roles,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await roles.SetGroupRolesAsync(
            id,
            request.RoleIds ?? [],
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        var rows = await roles.GetRolesForGroupAsync(id, cancellationToken);
        return Results.Ok(rows.Select(AccountContractMapper.ToResponse).ToList());
    }

    private static GroupResponse ToResponse(GroupInfo group)
        => new(group.Id, group.Name, group.Description, group.MemberCount, group.CreatedAt);

    private static IResult Validation(string field, string message)
        => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
