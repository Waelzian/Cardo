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
        var group = app.MapGroup("/api/users/{id:guid}/sessions");

        group.MapGet("", ListAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.SessionsRead));
        group.MapDelete("/{sid:guid}", RevokeAsync)
            .RequireAuthorization(PermissionPolicies.For(Mc609Permissions.SessionsRevoke));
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
        TokenRevocationStore revocations,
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

        await revocations.RevokeBySessionAsync(sid, cancellationToken);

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
