using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Management.Infrastructure;
using Mc609.Platform;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

/// <summary>自助注册与邮箱验证。注册开关与邮件可用性都来自平台设置。</summary>
public static class RegistrationEndpoints
{
    public static void MapRegistrationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapGet("/registration", GetStatusAsync);
        group.MapPost("/register", RegisterAsync)
            .RequireRateLimiting(RateLimitPolicies.PublicWrite);
        group.MapPost("/verify-email", VerifyEmailAsync)
            .RequireRateLimiting(RateLimitPolicies.PublicWrite);
        group.MapPost("/verify-email/resend", ResendAsync)
            .RequireRateLimiting(RateLimitPolicies.PublicWrite);
    }

    private static async Task<IResult> GetStatusAsync(
        PlatformSettingsStore store,
        CancellationToken cancellationToken)
    {
        var snapshot = await store.GetAsync(cancellationToken);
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
        var errors = new Dictionary<string, string[]>();
        Validation.Add(errors, "userName", Validation.ValidateUserName(request.UserName));
        Validation.Add(errors, "email", Validation.ValidateRequiredEmail(request.Email));
        Validation.Add(errors, "displayName", Validation.ValidateDisplayName(request.DisplayName));

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        if (string.IsNullOrEmpty(request.Password))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["password"] = ["密码不能为空。"],
            });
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
        await registration.VerifyEmailAsync(request.Token, httpContext.GetClientIp(), cancellationToken);
        return Results.Ok(new { message = "邮箱验证完成，现在可以登录。" });
    }

    private static async Task<IResult> ResendAsync(
        ResendVerificationRequest request,
        RegistrationService registration,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.UserName))
        {
            await registration.ResendVerificationAsync(request.UserName.Trim(), cancellationToken);
        }

        // 无论账号是否存在都返回同样的结果。
        return Results.Ok(new { message = "如果该账号待验证，验证邮件已重新发送。" });
    }
}
