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

        group.MapPost("/totp/verify", VerifyTotpAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
        group.MapPost("/recovery/verify", VerifyRecoveryAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
        group.MapPost("/passkey/begin", BeginPasskeyAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
        group.MapPost("/passkey/complete", CompletePasskeyAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);

        group.MapPost("/enroll/totp/begin", BeginEnrollmentAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
        group.MapPost("/enroll/totp/complete", CompleteEnrollmentAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
        group.MapPost("/enroll/passkey/begin", BeginPasskeyEnrollmentAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
        group.MapPost("/enroll/passkey/complete", CompletePasskeyEnrollmentAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.MfaVerify);
    }

    private static async Task<IResult> VerifyTotpAsync(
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
            MfaChallengeCookie.ReadToken(httpContext, request.ChallengeId),
            request.Code,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await LoginResultMapper.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    private static async Task<IResult> VerifyRecoveryAsync(
        LoginRecoveryVerifyRequest request,
        LoginMfaService mfa,
        SessionViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Validation("code", "请输入恢复码。");
        }

        var outcome = await mfa.VerifyRecoveryAsync(
            request.ChallengeId,
            MfaChallengeCookie.ReadToken(httpContext, request.ChallengeId),
            request.Code,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await LoginResultMapper.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    private static async Task<IResult> BeginPasskeyAsync(
        LoginPasskeyBeginRequest request,
        LoginMfaService mfa,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var options = await mfa.BeginPasskeyAsync(
            request.ChallengeId,
            MfaChallengeCookie.ReadToken(httpContext, request.ChallengeId),
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new PasskeyLoginBeginResponse(
            options.CeremonyId,
            PasskeyEndpoints.ParseOptions(options.OptionsJson)));
    }

    private static async Task<IResult> CompletePasskeyAsync(
        LoginPasskeyVerifyRequest request,
        LoginMfaService mfa,
        SessionViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var outcome = await mfa.CompletePasskeyAsync(
            request.ChallengeId,
            MfaChallengeCookie.ReadToken(httpContext, request.ChallengeId),
            request.CeremonyId,
            request.Assertion,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await LoginResultMapper.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    private static async Task<IResult> BeginEnrollmentAsync(
        LoginTotpEnrollRequest request,
        LoginEnrollmentService enrollments,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await enrollments.BeginTotpAsync(
            request.ChallengeId,
            MfaChallengeCookie.ReadToken(httpContext, request.ChallengeId),
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new LoginTotpEnrollBeginResponse(
            request.ChallengeId,
            result.Secret,
            result.OtpAuthUri));
    }

    private static async Task<IResult> CompleteEnrollmentAsync(
        LoginTotpEnrollCompleteRequest request,
        LoginEnrollmentService enrollments,
        SessionViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            return Validation("code", "请输入验证码。");
        }

        var outcome = await enrollments.CompleteTotpAsync(
            request.ChallengeId,
            MfaChallengeCookie.ReadToken(httpContext, request.ChallengeId),
            request.Code,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await LoginResultMapper.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    private static async Task<IResult> BeginPasskeyEnrollmentAsync(
        LoginPasskeyEnrollBeginRequest request,
        LoginEnrollmentService enrollments,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var options = await enrollments.BeginPasskeyAsync(
            request.ChallengeId,
            MfaChallengeCookie.ReadToken(httpContext, request.ChallengeId),
            request.Name,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new PasskeyRegisterBeginResponse(
            options.CeremonyId,
            PasskeyEndpoints.ParseOptions(options.OptionsJson)));
    }

    private static async Task<IResult> CompletePasskeyEnrollmentAsync(
        LoginPasskeyEnrollCompleteRequest request,
        LoginEnrollmentService enrollments,
        SessionViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var outcome = await enrollments.CompletePasskeyAsync(
            request.ChallengeId,
            MfaChallengeCookie.ReadToken(httpContext, request.ChallengeId),
            request.CeremonyId,
            request.Attestation,
            request.Name,
            httpContext.GetClientIp(),
            httpContext.GetUserAgent(),
            cancellationToken);

        return await LoginResultMapper.ToResultAsync(outcome, views, rotation, httpContext, cancellationToken);
    }

    private static IResult Validation(string field, string message)
        => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
