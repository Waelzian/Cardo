using System.Security.Claims;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

/// <summary>管理员查看并结束指定用户的会话。</summary>
public static class UserSessionsEndpoints
{
    public static void MapUserSessionsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users/{id:guid}/sessions")
            .RequireAuthorization(Mc609Defaults.PlatformAdminPolicy);

        group.MapGet("", ListAsync);
        group.MapDelete("/{sid:guid}", RevokeAsync);
    }

    private static async Task<IResult> ListAsync(
        Guid id,
        UserService users,
        SessionStore sessions,
        CancellationToken cancellationToken)
    {
        if (await users.FindByIdAsync(id, cancellationToken) is null)
        {
            return Results.NotFound();
        }

        var rows = await sessions.ListActiveAsync(id, cancellationToken);
        return Results.Ok(rows.Select(x => ContractMapper.ToResponse(x, null)).ToList());
    }

    private static async Task<IResult> RevokeAsync(
        Guid id,
        Guid sid,
        SessionStore sessions,
        AuditLogWriter audit,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var revoked = await sessions.RevokeAsync(sid, ownerUserId: null, cancellationToken);
        if (!revoked)
        {
            return Results.NotFound();
        }

        await audit.WriteAsync(
            "session.revoked",
            principal.GetUserId(),
            principal.Identity?.Name,
            "session",
            sid.ToString(),
            $$"""{"by":"admin","userId":"{{id}}"}""",
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.NoContent();
    }
}
