using Mc609.Data.Entities;
using Mc609.IdP.Models;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

/// <summary>已登录用户的自助安全设置：会话、TOTP、Passkey。</summary>
public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/account").RequireAuthorization();

        group.MapGet("/security", GetSecurityAsync);
        group.MapGet("/sessions", GetSessionsAsync);
        group.MapDelete("/sessions/{sid:guid}", RevokeSessionAsync);

        group.MapPost("/mfa/totp/begin", BeginTotpAsync);
        group.MapPost("/mfa/totp/confirm", ConfirmTotpAsync);
        group.MapDelete("/mfa/totp", RemoveTotpAsync);

        group.MapGet("/passkeys", GetPasskeysAsync);
        group.MapPost("/passkeys/begin", BeginPasskeyAsync);
        group.MapPost("/passkeys/complete", CompletePasskeyAsync);
        group.MapPut("/passkeys/{id:guid}", RenamePasskeyAsync);
        group.MapDelete("/passkeys/{id:guid}", DeletePasskeyAsync);
    }

    private static async Task<IResult> GetSecurityAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        PlatformSettingsStore settingsStore,
        PasskeyService passkeys,
        SessionStore sessions,
        CancellationToken cancellationToken)
    {
        var user = await LoadUserAsync(principal, users, cancellationToken);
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
            passkeyRows.Select(ContractMapper.ToResponse).ToList(),
            sessionRows.Select(x => ContractMapper.ToResponse(x, currentSid)).ToList()));
    }

    private static async Task<IResult> GetSessionsAsync(
        System.Security.Claims.ClaimsPrincipal principal,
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
        return Results.Ok(rows.Select(x => ContractMapper.ToResponse(x, currentSid)).ToList());
    }

    private static async Task<IResult> RevokeSessionAsync(
        Guid sid,
        System.Security.Claims.ClaimsPrincipal principal,
        SessionStore sessions,
        TokenRevocationStore revocations,
        AuditLogWriter audit,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var revoked = await sessions.RevokeAsync(sid, userId, cancellationToken);
        if (!revoked)
        {
            return Results.NotFound();
        }

        await revocations.RevokeBySessionAsync(sid, cancellationToken);

        await audit.WriteAsync(
            "session.revoked",
            userId,
            principal.Identity?.Name,
            "session",
            sid.ToString(),
            """{"by":"self"}""",
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> BeginTotpAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        TotpService totp,
        CancellationToken cancellationToken)
    {
        var user = await LoadUserAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var result = await totp.BeginEnrollmentAsync(user, Scope(user.Id), cancellationToken);
        return Results.Ok(new TotpBeginResponse(result.Secret, result.OtpAuthUri));
    }

    private static async Task<IResult> ConfirmTotpAsync(
        TotpCodeRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        TotpService totp,
        CancellationToken cancellationToken)
    {
        var user = await LoadUserAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await totp.ConfirmEnrollmentAsync(user, Scope(user.Id), request.Code, cancellationToken);
        return Results.Ok(new { message = "TOTP 已绑定。" });
    }

    private static async Task<IResult> RemoveTotpAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        TotpService totp,
        CancellationToken cancellationToken)
    {
        var user = await LoadUserAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await totp.RemoveAsync(user, user.Id, user.UserName, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetPasskeysAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var rows = await passkeys.ListAsync(userId.Value, cancellationToken);
        return Results.Ok(rows.Select(ContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> BeginPasskeyAsync(
        PasskeyRegisterBeginRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var user = await LoadUserAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var options = await passkeys.BeginRegistrationAsync(user, request.Name, cancellationToken);
        return Results.Ok(new PasskeyRegisterBeginResponse(
            options.CeremonyId,
            PasskeyEndpoints.ParseOptions(options.OptionsJson)));
    }

    private static async Task<IResult> CompletePasskeyAsync(
        PasskeyRegisterCompleteRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var user = await LoadUserAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var passkey = await passkeys.CompleteRegistrationAsync(
            user,
            request.CeremonyId,
            request.Attestation,
            request.Name,
            cancellationToken);

        return Results.Ok(ContractMapper.ToResponse(passkey));
    }

    private static async Task<IResult> RenamePasskeyAsync(
        Guid id,
        PasskeyUpdateRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var user = await LoadUserAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var passkey = await passkeys.RenameAsync(user, id, request.Name, cancellationToken);
        return Results.Ok(ContractMapper.ToResponse(passkey));
    }

    private static async Task<IResult> DeletePasskeyAsync(
        Guid id,
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var user = await LoadUserAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await passkeys.RemoveAsync(user, id, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<User?> LoadUserAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return null;
        }

        var user = await users.FindByIdAsync(userId.Value, cancellationToken);
        return user is { Status: UserStatuses.Active } ? user : null;
    }

    private static string Scope(Guid userId) => $"user:{userId:D}";
}
