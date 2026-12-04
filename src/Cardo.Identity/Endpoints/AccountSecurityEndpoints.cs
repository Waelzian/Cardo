using System.Security.Claims;
using Cardo.Identity.Settings;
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
        IdpSettingsStore settingsStore,
        PasskeyService passkeys,
        RecoveryCodeService recoveryCodes,
        SessionStore sessions,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var security = (await settingsStore.GetAsync(cancellationToken)).Security;
        var hasTotp = await users.HasTotpAsync(user.Id, cancellationToken);
        var availability = MfaPolicy.CheckAvailability(
            hasTotp,
            await users.HasMfaEligiblePasskeyAsync(user.Id, cancellationToken),
            security.Mfa);

        var passkeyRows = await passkeys.ListAsync(user.Id, cancellationToken);
        var sessionRows = await sessions.ListVisibleAsync(user.Id, cancellationToken);
        var currentSid = principal.GetSessionId();
        var remainingCodes = await recoveryCodes.CountAvailableAsync(user.Id, cancellationToken);

        return Results.Ok(new AccountSecurityResponse(
            MfaPolicy.FactorMethods(availability),
            MfaPolicy.EffectiveRequired(user, security.Mfa, availability),
            security.Mfa.Policy,
            security.Mfa.TotpEnabled,
            security.Mfa.PasskeyEnabled,
            security.Mfa.PasskeySatisfiesMfa,
            hasTotp,
            remainingCodes,
            passkeyRows.Select(AccountContractMapper.ToResponse).ToList(),
            sessionRows
                .Select(x => AccountContractMapper.ToResponse(x.Session, currentSid, x.Refreshable))
                .ToList()));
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

        var rows = await sessions.ListVisibleAsync(userId.Value, cancellationToken);
        var currentSid = principal.GetSessionId();
        return Results.Ok(rows
            .Select(x => AccountContractMapper.ToResponse(x.Session, currentSid, x.Refreshable))
            .ToList());
    }

    private static async Task<IResult> RevokeSessionAsync(
        Guid handle,
        ClaimsPrincipal principal,
        SessionRevocationService revocations,
        IdpAuditEventWriter audit,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        // 对外只接受 handle；会话与派生令牌在同一事务内撤销。
        var sid = await revocations.RevokeByHandleAsync(handle, userId, cancellationToken);
        if (sid is null)
        {
            return Results.NotFound();
        }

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
