using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>账户安全概览与会话管理。只允许浏览器会话。</summary>
public static class AccountSecurityEndpoints
{
    public static void MapAccountSecurityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/account")
            .RequireAuthorization(CardoDefaults.AccountSessionPolicy);

        group.MapGet("/security", GetSecurityAsync);
        group.MapGet("/sessions", GetSessionsAsync);
        group.MapDelete("/sessions/{handle:guid}", RevokeSessionAsync);
    }

    private static async Task<IResult> GetSecurityAsync(
        ClaimsPrincipal principal,
        UserService users,
        PlatformSettingsStore settingsStore,
        PasskeyService passkeys,
        SessionStore sessions,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var security = (await settingsStore.GetAsync(cancellationToken)).Security;
        var availability = MfaPolicy.CheckAvailability(
            await users.HasTotpAsync(user.Id, cancellationToken),
            await users.HasPasskeyAsync(user.Id, cancellationToken),
            security.Mfa);

        var passkeyRows = await passkeys.ListAsync(user.Id, cancellationToken);
        var sessionRows = await sessions.ListActiveAsync(user.Id, cancellationToken);
        var currentSid = principal.GetSessionId();

        return Results.Ok(new AccountSecurityResponse(
            MfaPolicy.AllowedMethods(availability),
            MfaPolicy.IsRequired(user, security),
            security.Mfa.Policy,
            security.Mfa.TotpEnabled,
            security.Mfa.PasskeyEnabled,
            security.Mfa.PasskeySatisfiesMfa,
            passkeyRows.Select(AccountContractMapper.ToResponse).ToList(),
            sessionRows.Select(x => AccountContractMapper.ToResponse(x, currentSid)).ToList()));
    }

    private static async Task<IResult> GetSessionsAsync(
        ClaimsPrincipal principal,
        SessionStore sessions,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var rows = await sessions.ListActiveAsync(userId.Value, cancellationToken);
        var currentSid = principal.GetSessionId();
        return Results.Ok(rows.Select(x => AccountContractMapper.ToResponse(x, currentSid)).ToList());
    }

    private static async Task<IResult> RevokeSessionAsync(
        Guid handle,
        ClaimsPrincipal principal,
        SessionStore sessions,
        TokenRevocationStore revocations,
        AuditEventWriter audit,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        // 对外只接受 handle；服务端反查 sid 后再撤销会话与派生令牌。
        var sid = await sessions.RevokeByHandleAsync(handle, userId, cancellationToken);
        if (sid is null)
        {
            return Results.NotFound();
        }

        await revocations.RevokeBySessionAsync(sid.Value, cancellationToken);

        await audit.WriteAsync(
            "session.revoked",
            userId,
            principal.Identity?.Name,
            "session",
            handle.ToString(),
            """{"by":"self"}""",
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.NoContent();
    }
}
