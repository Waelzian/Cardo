using System.Security.Claims;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>管理员查看与撤销指定用户的会话。</summary>
public static class UserSessionsAdminEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.SessionsRead);
    private static readonly string Revoke = PermissionPolicies.For(CardoPermissions.SessionsRevoke);

    public static void MapUserSessionsAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/identity/users/{id:guid}/sessions");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapDelete("/{handle:guid}", RevokeAsync).RequireAuthorization(Revoke);
    }

    private static async Task<IResult> ListAsync(
        Guid id,
        SessionStore sessions,
        CancellationToken cancellationToken)
    {
        var rows = await sessions.ListActiveAsync(id, cancellationToken);
        return Results.Ok(rows.Select(x => AccountContractMapper.ToResponse(x, null)).ToList());
    }

    private static async Task<IResult> RevokeAsync(
        Guid id,
        Guid handle,
        ClaimsPrincipal principal,
        SessionStore sessions,
        TokenRevocationStore revocations,
        AuditEventWriter audit,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // 对外只接受 handle；只允许撤销属于路径用户的会话。
        var sid = await sessions.RevokeByHandleAsync(handle, id, cancellationToken);
        if (sid is null)
        {
            return Results.NotFound();
        }

        await revocations.RevokeBySessionAsync(sid.Value, cancellationToken);

        await audit.WriteAsync(
            "session.revoked",
            principal.GetUserId(),
            principal.Identity?.Name,
            "session",
            handle.ToString(),
            """{"by":"admin"}""",
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.NoContent();
    }
}
