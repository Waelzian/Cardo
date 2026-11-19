using System.Security.Claims;
using Mc609.Data.Entities;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Mc609.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

/// <summary>
/// 账户资料与凭据。读取/写入资料允许 Cookie 会话或 Bearer；密码与邮箱变更只允许浏览器会话。
/// </summary>
public static class AccountProfileEndpoints
{
    public static void MapAccountProfileEndpoints(this IEndpointRouteBuilder app)
    {
        var profile = app.MapGroup("/api/account")
            .RequireAuthorization(Mc609Defaults.AccountApiPolicy)
            .RequireCors(Mc609Defaults.AccountCorsPolicy);

        profile.MapGet("/profile", GetProfileAsync);
        profile.MapPut("/profile", UpdateProfileAsync);

        var session = app.MapGroup("/api/account")
            .RequireAuthorization(Mc609Defaults.AccountSessionPolicy);

        session.MapPost("/password", ChangePasswordAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
        session.MapPost("/email/change", RequestEmailChangeAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);

        app.MapPost("/api/account/email/verify", VerifyEmailChangeAsync)
            .RequireRateLimiting(RateLimitPolicies.PublicWrite);
    }

    private static async Task<IResult> GetProfileAsync(
        ClaimsPrincipal principal,
        UserService users,
        PlatformSettingsStore settingsStore,
        CancellationToken cancellationToken)
    {
        if (AccountAccess.RequireScope(principal, Mc609Scopes.Profile) is { } denied)
        {
            return denied;
        }

        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var smtpEnabled = (await settingsStore.GetAsync(cancellationToken)).Smtp.Enabled;
        return Results.Ok(ToResponse(user, smtpEnabled));
    }

    private static async Task<IResult> UpdateProfileAsync(
        UpdateProfileRequest request,
        ClaimsPrincipal principal,
        UserService users,
        AccountProfileService profile,
        PlatformSettingsStore settingsStore,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (AccountAccess.RequireScope(principal, Mc609Scopes.ProfileWrite) is { } denied)
        {
            return denied;
        }

        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var error = Validation.ValidateDisplayName(request.DisplayName);
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["displayName"] = [error],
            });
        }

        await profile.UpdateDisplayNameAsync(
            user,
            request.DisplayName,
            httpContext.GetClientIp(),
            cancellationToken);

        var smtpEnabled = (await settingsStore.GetAsync(cancellationToken)).Smtp.Enabled;
        return Results.Ok(ToResponse(user, smtpEnabled));
    }

    private static async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        ClaimsPrincipal principal,
        UserService users,
        AccountPasswordService passwords,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null || principal.GetSessionId() is not { } sid)
        {
            return Results.Unauthorized();
        }

        var revoked = await passwords.ChangeAsync(
            user,
            sid,
            request.CurrentPassword,
            request.NewPassword,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new ChangePasswordResponse(revoked));
    }

    private static async Task<IResult> RequestEmailChangeAsync(
        ChangeEmailRequest request,
        ClaimsPrincipal principal,
        UserService users,
        AccountProfileService profile,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var error = Validation.ValidateRequiredEmail(request.Email);
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["email"] = [error],
            });
        }

        await profile.RequestEmailChangeAsync(
            user,
            request.Email,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new ChangeEmailResponse(request.Email.Trim()));
    }

    private static async Task<IResult> VerifyEmailChangeAsync(
        VerifyEmailChangeRequest request,
        AccountProfileService profile,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["token"] = ["验证链接无效或已过期。"],
            });
        }

        await profile.ConfirmEmailChangeAsync(
            request.Token,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new { message = "邮箱已更新。" });
    }

    private static AccountProfileResponse ToResponse(User user, bool smtpEnabled)
        => new(
            user.UserName,
            user.DisplayName,
            user.Email,
            user.EmailVerifiedAt is not null,
            user.CreatedAt,
            user.LastLoginAt,
            smtpEnabled);
}
