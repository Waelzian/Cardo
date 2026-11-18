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

        group.MapGet("/step-up/methods", GetStepUpMethodsAsync);
        group.MapPost("/step-up/passkey/begin", BeginStepUpPasskeyAsync);
        group.MapPost("/step-up", StepUpAsync)
            .RequireRateLimiting(RateLimitPolicies.StepUp);

        group.MapPost("/mfa/totp/begin", BeginTotpAsync);
        group.MapPost("/mfa/totp/confirm", ConfirmTotpAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        group.MapDelete("/mfa/totp", RemoveTotpAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);

        group.MapGet("/passkeys", GetPasskeysAsync);
        group.MapPost("/passkeys/begin", BeginPasskeyAsync);
        group.MapPost("/passkeys/complete", CompletePasskeyAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        group.MapPut("/passkeys/{id:guid}", RenamePasskeyAsync);
        group.MapDelete("/passkeys/{id:guid}", DeletePasskeyAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

    private static async Task<IResult> GetSecurityAsync(
        System.Security.Claims.ClaimsPrincipal principal,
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

    private static async Task<IResult> GetStepUpMethodsAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        StepUpService stepUp,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var methods = await stepUp.GetMethodsAsync(user, cancellationToken);
        return Results.Ok(new StepUpMethodsResponse(methods.Password, methods.Totp, methods.Passkey));
    }

    private static async Task<IResult> BeginStepUpPasskeyAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var options = await passkeys.BeginStepUpAsync(user, cancellationToken);
        return Results.Ok(new StepUpPasskeyBeginResponse(
            options.CeremonyId,
            PasskeyEndpoints.ParseOptions(options.OptionsJson)));
    }

    private static async Task<IResult> StepUpAsync(
        StepUpRequest request,
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        StepUpService stepUp,
        SessionStore sessions,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null || principal.GetSessionId() is not { } sid)
        {
            return Results.Unauthorized();
        }

        var session = await sessions.FindActiveAsync(sid, cancellationToken);
        if (session is null)
        {
            return Results.Unauthorized();
        }

        var method = request.Method?.Trim().ToLowerInvariant();
        StepUpResult result;

        switch (method)
        {
            case "pwd":
                result = await stepUp.VerifyPasswordAsync(
                    session,
                    user,
                    request.Password ?? string.Empty,
                    httpContext.GetClientIp(),
                    cancellationToken);
                break;

            case "otp":
                if (string.IsNullOrWhiteSpace(request.Code))
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["code"] = ["请输入验证码。"],
                    });
                }

                result = await stepUp.VerifyTotpAsync(
                    session,
                    user,
                    request.Code,
                    httpContext.GetClientIp(),
                    cancellationToken);
                break;

            case "fido":
                if (string.IsNullOrWhiteSpace(request.CeremonyId) || request.Assertion is null)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["assertion"] = ["通行密钥验证不完整，请重试。"],
                    });
                }

                result = await stepUp.VerifyPasskeyAsync(
                    session,
                    user,
                    request.CeremonyId,
                    request.Assertion.Value,
                    httpContext.GetClientIp(),
                    cancellationToken);
                break;

            default:
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["method"] = ["请选择密码、验证器或通行密钥。"],
                });
        }

        return Results.Ok(new StepUpResponse(result.ElevatedAt, result.Method, result.WindowSeconds));
    }

    private static async Task<IResult> BeginTotpAsync(
        System.Security.Claims.ClaimsPrincipal principal,
        UserService users,
        TotpService totp,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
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
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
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
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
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
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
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
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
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
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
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
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await passkeys.RemoveAsync(user, id, cancellationToken);
        return Results.NoContent();
    }

    private static string Scope(Guid userId) => $"user:{userId:D}";
}
