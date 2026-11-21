using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>登录期间的 MFA 步骤。每个接口单独限流，防止验证码被穷举。</summary>
public static class MfaEndpoints
{
    public static void MapMfaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth/mfa");

        group.MapPost("/totp/verify", VerifyAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
        group.MapPost("/enroll/totp/begin", BeginEnrollmentAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
        group.MapPost("/enroll/totp/complete", CompleteEnrollmentAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
    }

    private static async Task<IResult> VerifyAsync(
        LoginTotpVerifyRequest request,
        LoginMfaService mfa,
        SessionViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Validation("code", "请输入验证码。");
        }

        var outcome = await mfa.VerifyTotpAsync(
            request.ChallengeId,
            request.Code,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await LoginResultMapper.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    private static async Task<IResult> BeginEnrollmentAsync(
        LoginTotpEnrollRequest request,
        LoginMfaService mfa,
        CancellationToken cancellationToken)
    {
        var result = await mfa.BeginEnrollmentAsync(request.ChallengeId, cancellationToken);
        return Results.Ok(new LoginTotpEnrollBeginResponse(
            request.ChallengeId,
            result.Secret,
            result.OtpAuthUri));
    }

    private static async Task<IResult> CompleteEnrollmentAsync(
        LoginTotpEnrollCompleteRequest request,
        LoginMfaService mfa,
        SessionViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Validation("code", "请输入验证码。");
        }

        var outcome = await mfa.CompleteEnrollmentAsync(
            request.ChallengeId,
            request.Code,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await LoginResultMapper.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    private static IResult Validation(string field, string message)
        => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
