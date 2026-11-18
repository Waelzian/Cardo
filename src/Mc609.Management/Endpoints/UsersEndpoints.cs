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

public static class UsersEndpoints
{
    public static void MapUsersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users");

        group.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersRead));
        group.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersRead));
        group.MapPost("", CreateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersWrite));
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersWrite));
        group.MapPost("/{id:guid}/status", SetStatusAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}/groups", SetGroupsAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}/roles", SetRolesAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/invitation", ResendInvitationAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersWrite));
        group.MapPost("/{id:guid}/mfa/reset", ResetMfaAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.UsersWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        string? search,
        string? status,
        Guid? groupId,
        int? page,
        int? pageSize,
        UserQueryService query,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        var currentPage = page ?? 1;
        var currentSize = pageSize ?? 20;

        var result = await query.ListAsync(search, status, groupId, currentPage, currentSize, cancellationToken);
        var groupNames = await groups.GroupNamesForUsersAsync(
            result.Items.Select(x => x.Id).ToList(),
            cancellationToken);

        var items = result.Items
            .Select(x => ContractMapper.ToResponse(
                x,
                groupNames.TryGetValue(x.Id, out var names) ? names : []))
            .ToList();

        return Results.Ok(new UserListResponse(items, result.Total, currentPage, currentSize));
    }

    private static async Task<IResult> CreateAsync(
        CreateUserRequest request,
        UserAdminService admin,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        Validation.Add(errors, "userName", Validation.ValidateUserName(request.UserName));
        Validation.Add(errors, "email", Validation.ValidateOptionalEmail(request.Email));
        Validation.Add(errors, "displayName", Validation.ValidateDisplayName(request.DisplayName));

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var input = new CreateUserInput(
            request.UserName,
            request.Email,
            request.DisplayName,
            request.RoleIds ?? [],
            request.MfaRequired,
            request.GroupIds ?? [],
            request.SendInvitation);

        var result = await admin.CreateAsync(
            input,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(new CreateUserResponse(
            ContractMapper.ToResponse(result.Detail),
            ContractMapper.ToResponse(result.Invitation)));
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        UserQueryService query,
        CancellationToken cancellationToken)
        => Results.Ok(ContractMapper.ToResponse(await query.GetAsync(id, cancellationToken)));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateUserRequest request,
        UserAdminService admin,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        Validation.Add(errors, "email", Validation.ValidateOptionalEmail(request.Email));
        Validation.Add(errors, "displayName", Validation.ValidateDisplayName(request.DisplayName));

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var input = new UpdateUserInput(
            request.DisplayName,
            request.Email,
            request.RoleIds ?? [],
            request.MfaRequired,
            request.GroupIds ?? []);

        var detail = await admin.UpdateAsync(
            id,
            input,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> SetStatusAsync(
        Guid id,
        UpdateUserStatusRequest request,
        UserAdminService admin,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var detail = await admin.SetStatusAsync(
            id,
            request.Status,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        UserAdminService admin,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await admin.DeleteAsync(
            id,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> SetGroupsAsync(
        Guid id,
        SetUserGroupsRequest request,
        UserAdminService admin,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var detail = await admin.SetGroupsAsync(
            id,
            request.GroupIds ?? [],
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> SetRolesAsync(
        Guid id,
        SetUserRolesRequest request,
        UserAdminService admin,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var detail = await admin.SetRolesAsync(
            id,
            request.RoleIds ?? [],
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> ResendInvitationAsync(
        Guid id,
        UserAdminService admin,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var invitation = await admin.ResendInvitationAsync(
            id,
            principal.GetUserId() ?? Guid.Empty,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(invitation));
    }

    private static async Task<IResult> ResetMfaAsync(
        Guid id,
        UserAdminService admin,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var detail = await admin.ResetMfaAsync(
            id,
            principal.GetUserId() ?? Guid.Empty,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(detail));
    }
}
