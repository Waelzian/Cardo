using System.Security.Claims;
using Cardo.ControlPanel.Contracts;
using Cardo.ControlPanel.Services;
using Cardo.Platform.Http;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ControlPanel.Endpoints;

/// <summary>项目、环境空间与成员授权管理端点。</summary>
public static class WorkspaceEndpoints
{
    private static readonly string PlatformAdmin = PermissionPolicies.For(CardoPermissions.PlatformAdmin);

    public static void MapWorkspaceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/environments/accessible", GetAccessibleAsync)
            .RequireAuthorization();

        var projects = app.MapGroup("/api/projects").RequireAuthorization(PlatformAdmin);
        projects.MapGet("", ListProjectsAsync);
        projects.MapPost("", CreateProjectAsync);
        projects.MapPut("/{id:guid}", UpdateProjectAsync);
        projects.MapDelete("/{id:guid}", DeleteProjectAsync);
        projects.MapGet("/{projectId:guid}/environments", ListEnvironmentsAsync);
        projects.MapPost("/{projectId:guid}/environments", CreateEnvironmentAsync);

        var environments = app.MapGroup("/api/environments");
        environments.MapPut("/{id:guid}", UpdateEnvironmentAsync).RequireAuthorization(PlatformAdmin);
        environments.MapDelete("/{id:guid}", DeleteEnvironmentAsync).RequireAuthorization(PlatformAdmin);
        environments.MapGet("/{id:guid}/members", ListMembersAsync).RequireAuthorization();
        environments.MapPut("/{id:guid}/members", UpsertMemberAsync).RequireAuthorization();
        environments.MapDelete("/{id:guid}/members/{userId:guid}", RemoveMemberAsync).RequireAuthorization();
    }

    private static async Task<IResult> GetAccessibleAsync(
        ClaimsPrincipal principal,
        WorkspaceService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetAccessibleAsync(principal, cancellationToken));

    private static async Task<IResult> ListProjectsAsync(
        WorkspaceService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListProjectsAsync(cancellationToken));

    private static async Task<IResult> CreateProjectAsync(
        CreateProjectRequest request,
        WorkspaceService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalid(WorkspaceService.ValidateProject(request.Slug, request.Name, requireSlug: true));
        var created = await service.CreateProjectAsync(
            request,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
        return Results.Created($"/api/projects/{created.Id}", created);
    }

    private static async Task<IResult> UpdateProjectAsync(
        Guid id,
        UpdateProjectRequest request,
        WorkspaceService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalid(WorkspaceService.ValidateProject(null, request.Name, requireSlug: false));
        return Results.Ok(await service.UpdateProjectAsync(
            id,
            request,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken));
    }

    private static async Task<IResult> DeleteProjectAsync(
        Guid id,
        WorkspaceService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        await service.DeleteProjectAsync(
            id,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListEnvironmentsAsync(
        Guid projectId,
        WorkspaceService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListEnvironmentsAsync(projectId, cancellationToken));

    private static async Task<IResult> CreateEnvironmentAsync(
        Guid projectId,
        CreateEnvironmentRequest request,
        WorkspaceService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalid(WorkspaceService.ValidateEnvironment(request.Slug, request.Name, request.Tier, requireSlug: true));
        var created = await service.CreateEnvironmentAsync(
            projectId,
            request,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
        return Results.Created($"/api/environments/{created.Id}", created);
    }

    private static async Task<IResult> UpdateEnvironmentAsync(
        Guid id,
        UpdateEnvironmentRequest request,
        WorkspaceService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalid(WorkspaceService.ValidateEnvironment(null, request.Name, request.Tier, requireSlug: false));
        return Results.Ok(await service.UpdateEnvironmentAsync(
            id,
            request,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken));
    }

    private static async Task<IResult> DeleteEnvironmentAsync(
        Guid id,
        WorkspaceService service,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        await service.DeleteEnvironmentAsync(
            id,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListMembersAsync(
        Guid id,
        ClaimsPrincipal principal,
        WorkspaceMemberService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListMembersAsync(id, principal, cancellationToken));

    private static async Task<IResult> UpsertMemberAsync(
        Guid id,
        UpsertEnvironmentMemberRequest request,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceMemberService service,
        CancellationToken cancellationToken)
    {
        ThrowIfInvalid(WorkspaceMemberService.ValidateUpsert(request));
        return Results.Ok(await service.UpsertMemberAsync(
            id,
            request,
            principal,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken));
    }

    private static async Task<IResult> RemoveMemberAsync(
        Guid id,
        Guid userId,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        WorkspaceMemberService service,
        CancellationToken cancellationToken)
    {
        await service.RemoveMemberAsync(
            id,
            userId,
            principal,
            ActorId(principal),
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
        return Results.NoContent();
    }

    private static Guid? ActorId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static void ThrowIfInvalid(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                ApiErrorCodes.ValidationFailed,
                "请求参数校验失败。",
                errors);
        }
    }
}
