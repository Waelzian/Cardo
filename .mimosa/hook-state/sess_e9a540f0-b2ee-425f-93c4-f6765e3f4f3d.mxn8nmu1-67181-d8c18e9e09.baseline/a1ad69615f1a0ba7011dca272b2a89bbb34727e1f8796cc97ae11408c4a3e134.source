using Cardo.Identity.Contracts;
using Cardo.Identity.Settings;
using Cardo.Identity.Infrastructure;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Platform;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>自助注册与邮箱验证。注册成功不代表可登录，必须先完成邮箱验证。</summary>
public static class RegistrationEndpoints
{
    public static void MapRegistrationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapGet("/registration", GetStatusAsync);
        group.MapPost("/register", RegisterAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.PublicWrite);
        group.MapPost("/verify-email", VerifyEmailAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.PublicWrite);
        group.MapPost("/verify-email/resend", ResendAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.PublicWrite);
    }

    private static async Task<IResult> GetStatusAsync(
        IdpSettingsStore settingsStore,
        CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        return Results.Ok(new RegistrationStatusResponse(
            snapshot.Security.Registration.SelfRegistrationEnabled,
            snapshot.Smtp.Enabled));
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        RegistrationService registration,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var userNameError = IdentityValidation.ValidateUserName(request.UserName);
        if (userNameError is not null)
        {
            return Validation("userName", userNameError);
        }

        var emailError = IdentityValidation.ValidateRequiredEmail(request.Email);
        if (emailError is not null)
        {
            return Validation("email", emailError);
        }

        var displayNameError = IdentityValidation.ValidateDisplayName(request.DisplayName);
        if (displayNameError is not null)
        {
            return Validation("displayName", displayNameError);
        }

        if (string.IsNullOrEmpty(request.Password)
            || request.Password.Length > PasswordPolicy.MaxLength)
        {
            return Validation("password", "密码不符合要求。");
        }

        await registration.RegisterAsync(
            request.UserName,
            request.Email,
            request.DisplayName,
            request.Password,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new RegisterResponse(request.UserName.Trim(), "pending_verification"));
    }

    private static async Task<IResult> VerifyEmailAsync(
        VerifyEmailRequest request,
        RegistrationService registration,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return Validation("token", "验证链接无效或已过期。");
        }

        await registration.VerifyEmailAsync(
            request.Token,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new { message = "邮箱已验证。" });
    }

    private static async Task<IResult> ResendAsync(
        ResendVerificationRequest request,
        RegistrationService registration,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserName))
        {
            return Validation("userName", "请输入登录名。");
        }

        await registration.ResendVerificationAsync(request.UserName, cancellationToken);
        return Results.Ok(new { message = "如果账号存在且未验证，验证邮件已重新发送。" });
    }

    private static IResult Validation(string field, string message)
        => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
