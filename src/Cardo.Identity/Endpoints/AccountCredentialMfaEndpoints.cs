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

public static partial class AccountCredentialEndpoints
{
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
}
