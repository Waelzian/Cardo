using System.Security.Claims;
using Cardo.Data.Entities;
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

/// <summary>身份管理：用户列表、详情、建号、状态、角色、组、邀请与 MFA 重置。</summary>
public static class UsersAdminEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.UsersRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.UsersWrite);

    public static void MapUsersAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity/users");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/status", SetStatusAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}/groups", SetGroupsAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}/roles", SetRolesAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/invitation", ResendInvitationAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/{id:guid}/mfa/reset", ResetMfaAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        string? search,
        string? status,
        Guid? groupId,
        int? page,
        int? pageSize,
        UserQueryService users,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        var pageNumber = Math.Max(page ?? 1, 1);
        var size = Math.Clamp(pageSize ?? 20, 1, 100);

        var result = await users.ListAsync(
            search,
            status,
            groupId,
            pageNumber,
            size,
            cancellationToken);

        var groupNames = await groups.GroupNamesForUsersAsync(
            result.Items.Select(x => x.Id).ToList(),
            cancellationToken);

        var items = result.Items
            .Select(item => AccountContractMapper.ToResponse(
                item,
                groupNames.TryGetValue(item.Id, out var names) ? names : []))
            .ToList();

        return Results.Ok(new UserListResponse(items, result.Total, pageNumber, size));
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        UserQueryService users,
        CancellationToken cancellationToken)
        => Results.Ok(AccountContractMapper.ToResponse(await users.GetAsync(id, cancellationToken)));

    private static async Task<IResult> CreateAsync(
        CreateUserRequest request,
        UserAdminService users,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var error = ValidateCreate(request);
        if (error is not null)
        {
            return Results.ValidationProblem(error);
        }

        var result = await users.CreateAsync(
            new CreateUserInput(
                request.UserName.Trim(),
                request.Email?.Trim(),
                request.DisplayName?.Trim(),
                request.RoleIds ?? [],
                request.MfaRequired,
                request.GroupIds ?? [],
                request.SendInvitation),
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(new CreateUserResponse(
            AccountContractMapper.ToResponse(result.Detail),
            new InvitationInfo(result.Invitation.Url, result.Invitation.ExpiresAt, result.Invitation.EmailSent)));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateUserRequest request,
        UserAdminService users,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        IdentityValidation.Add(errors, "displayName", IdentityValidation.ValidateDisplayName(request.DisplayName));
        IdentityValidation.Add(errors, "email", IdentityValidation.ValidateOptionalEmail(request.Email));
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var detail = await users.UpdateAsync(
            id,
            new UpdateUserInput(
                request.DisplayName?.Trim() ?? string.Empty,
                request.Email?.Trim(),
                request.RoleIds ?? [],
                request.MfaRequired,
                request.GroupIds ?? []),
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(AccountContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> SetStatusAsync(
        Guid id,
        UpdateUserStatusRequest request,
        UserAdminService users,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        if (request.Status is not (UserStatuses.Active or UserStatuses.Disabled))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["status"] = ["状态只能是 active 或 disabled。"],
            });
        }

        var detail = await users.SetStatusAsync(
            id,
            request.Status,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(AccountContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        UserAdminService users,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await users.DeleteAsync(
            id,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> SetGroupsAsync(
        Guid id,
        SetUserGroupsRequest request,
        UserAdminService users,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var detail = await users.SetGroupsAsync(
            id,
            request.GroupIds ?? [],
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(AccountContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> SetRolesAsync(
        Guid id,
        SetUserRolesRequest request,
        UserAdminService users,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var detail = await users.SetRolesAsync(
            id,
            request.RoleIds ?? [],
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(AccountContractMapper.ToResponse(detail));
    }

    private static async Task<IResult> ResendInvitationAsync(
        Guid id,
        UserAdminService users,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var invitation = await users.ResendInvitationAsync(
            id,
            principal.GetUserId()!.Value,
            cancellationToken);

        return Results.Ok(new InvitationInfo(
            invitation.Url,
            invitation.ExpiresAt,
            invitation.EmailSent));
    }

    private static async Task<IResult> ResetMfaAsync(
        Guid id,
        UserAdminService users,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var detail = await users.ResetMfaAsync(
            id,
            principal.GetUserId()!.Value,
            principal.Identity?.Name,
            cancellationToken);

        return Results.Ok(AccountContractMapper.ToResponse(detail));
    }

    private static Dictionary<string, string[]>? ValidateCreate(CreateUserRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        IdentityValidation.Add(errors, "userName", IdentityValidation.ValidateUserName(request.UserName));
        IdentityValidation.Add(errors, "email", IdentityValidation.ValidateOptionalEmail(request.Email));
        IdentityValidation.Add(errors, "displayName", IdentityValidation.ValidateDisplayName(request.DisplayName));
        return errors.Count > 0 ? errors : null;
    }
}
