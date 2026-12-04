using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using StoreStepUpMethods = Cardo.Identity.Stores.StepUpMethods;

namespace Cardo.Identity.Endpoints;

/// <summary>账户的 step-up、TOTP 与通行密钥管理。</summary>
public static class AccountCredentialEndpoints
{
    public static void MapAccountCredentialEndpoints(this IEndpointRouteBuilder app)
    {
        // 门户用会话；控制面 BFF 用首方面板令牌，二者都映射到同一个 IdP 会话。
        var group = app.MapGroup("/api/account")
            .RequireAuthorization(CardoDefaults.AccountPanelPolicy);

        group.MapGet("/step-up/methods", GetStepUpMethodsAsync);
        group.MapPost("/step-up/passkey/begin", BeginStepUpPasskeyAsync);
        group.MapPost("/step-up", StepUpAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.StepUp);

        group.MapPost("/mfa/totp/begin", BeginTotpAsync);
        group.MapPost("/mfa/totp/confirm", ConfirmTotpAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);
        group.MapDelete("/mfa/totp", RemoveTotpAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);

        group.MapGet("/mfa/recovery-codes", GetRecoveryCodesAsync);
        group.MapPost("/mfa/recovery-codes/regenerate", RegenerateRecoveryCodesAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);

        group.MapGet("/passkeys", GetPasskeysAsync);
        group.MapPost("/passkeys/begin", BeginPasskeyAsync);
        group.MapPost("/passkeys/complete", CompletePasskeyAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);
        group.MapPut("/passkeys/{id:guid}", RenamePasskeyAsync);
        group.MapDelete("/passkeys/{id:guid}", DeletePasskeyAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);
    }

    private static async Task<IResult> GetStepUpMethodsAsync(
        ClaimsPrincipal principal,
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
        return Results.Ok(new StepUpMethodsResponse(
            methods.Password,
            methods.Totp,
            methods.Passkey,
            methods.Recovery));
    }

    private static async Task<IResult> BeginStepUpPasskeyAsync(
        ClaimsPrincipal principal,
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
        ClaimsPrincipal principal,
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
            case StoreStepUpMethods.Password:
                result = await stepUp.VerifyPasswordAsync(
                    session,
                    user,
                    request.Password ?? string.Empty,
                    httpContext.GetClientIp(),
                    cancellationToken);
                break;

            case StoreStepUpMethods.Totp:
                if (string.IsNullOrWhiteSpace(request.Code))
                {
                    return Validation("code", "请输入验证码。");
                }

                result = await stepUp.VerifyTotpAsync(
                    session,
                    user,
                    request.Code,
                    httpContext.GetClientIp(),
                    cancellationToken);
                break;

            case StoreStepUpMethods.Passkey:
                if (string.IsNullOrWhiteSpace(request.CeremonyId) || request.Assertion is null)
                {
                    return Validation("assertion", "通行密钥验证不完整，请重试。");
                }

                result = await stepUp.VerifyPasskeyAsync(
                    session,
                    user,
                    request.CeremonyId,
                    request.Assertion.Value,
                    httpContext.GetClientIp(),
                    cancellationToken);
                break;

            case StoreStepUpMethods.Recovery:
                if (string.IsNullOrWhiteSpace(request.Code))
                {
                    return Validation("code", "请输入恢复码。");
                }

                result = await stepUp.VerifyRecoveryAsync(
                    session,
                    user,
                    request.Code,
                    httpContext.GetClientIp(),
                    cancellationToken);
                break;

            default:
                return Validation("method", "请选择密码、验证器、通行密钥或恢复码。");
        }

        return Results.Ok(new StepUpResponse(result.ElevatedAt, result.Method, result.WindowSeconds));
    }

    private static async Task<IResult> BeginTotpAsync(
        ClaimsPrincipal principal,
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
        ClaimsPrincipal principal,
        UserService users,
        TotpService totp,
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

        var codes = await totp.ConfirmEnrollmentAsync(user, Scope(user.Id), request.Code, cancellationToken);

        // 绑定用的验证码就是一次有效的 otp 认证，直接提升会话。
        await stepUp.CompleteEnrollmentAsync(
            session,
            user,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new TotpConfirmResponse(codes));
    }

    private static async Task<IResult> RemoveTotpAsync(
        ClaimsPrincipal principal,
        UserService users,
        TotpService totp,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await totp.RemoveAsync(
            user,
            user.Id,
            user.UserName,
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetRecoveryCodesAsync(
        ClaimsPrincipal principal,
        RecoveryCodeService recoveryCodes,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var remaining = await recoveryCodes.CountAvailableAsync(userId.Value, cancellationToken);
        return Results.Ok(new RecoveryCodesStatusResponse(remaining));
    }

    private static async Task<IResult> RegenerateRecoveryCodesAsync(
        ClaimsPrincipal principal,
        UserService users,
        RecoveryCodeService recoveryCodes,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var codes = await recoveryCodes.RegenerateAsync(
            user,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new RecoveryCodesResponse(codes));
    }

    private static async Task<IResult> GetPasskeysAsync(
        ClaimsPrincipal principal,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var rows = await passkeys.ListAsync(userId.Value, cancellationToken);
        return Results.Ok(rows.Select(AccountContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> BeginPasskeyAsync(
        PasskeyRegisterBeginRequest request,
        ClaimsPrincipal principal,
        UserService users,
        PasskeyRegistrationService registrations,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var options = await registrations.BeginAsync(
            user,
            PasskeyCeremonyPurpose.Register,
            null,
            request.Name,
            cancellationToken);

        return Results.Ok(new PasskeyRegisterBeginResponse(
            options.CeremonyId,
            PasskeyEndpoints.ParseOptions(options.OptionsJson)));
    }

    private static async Task<IResult> CompletePasskeyAsync(
        PasskeyRegisterCompleteRequest request,
        ClaimsPrincipal principal,
        UserService users,
        PasskeyRegistrationService registrations,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var result = await registrations.CompleteAsync(
            user,
            PasskeyCeremonyPurpose.Register,
            null,
            request.CeremonyId,
            request.Attestation,
            request.Name,
            cancellationToken);

        return Results.Ok(new PasskeyRegisterCompleteResponse(
            AccountContractMapper.ToResponse(result.Passkey),
            result.RecoveryCodes));
    }

    private static async Task<IResult> RenamePasskeyAsync(
        Guid id,
        PasskeyUpdateRequest request,
        ClaimsPrincipal principal,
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
        return Results.Ok(AccountContractMapper.ToResponse(passkey));
    }

    private static async Task<IResult> DeletePasskeyAsync(
        Guid id,
        ClaimsPrincipal principal,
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

    private static IResult Validation(string field, string message)
        => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
