using System.Security.Claims;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using StoreStepUpMethods = Cardo.Identity.Stores.StepUpMethods;

namespace Cardo.Identity.Endpoints;

public static partial class AccountCredentialEndpoints
{
    /// <summary>门户 /step-up 允许跳回的 origin：只接受已启用系统客户端注册的回调地址。</summary>
    private static async Task<IResult> GetStepUpReturnOriginsAsync(
        IdpDbContext db,
        CancellationToken cancellationToken)
    {
        var uris = await db.OidcClients
            .AsNoTracking()
            .Where(client => client.IsSystem && client.Enabled)
            .SelectMany(client => client.RedirectUris
                .Where(uri => uri.Kind == OidcRedirectUriKinds.Redirect)
                .Select(uri => uri.Uri))
            .ToListAsync(cancellationToken);

        var origins = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in uris)
        {
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https")
            {
                origins.Add(uri.GetLeftPart(UriPartial.Authority));
            }
        }

        return Results.Ok(new
        {
            origins = origins.OrderBy(x => x, StringComparer.Ordinal).ToList(),
        });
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
}
