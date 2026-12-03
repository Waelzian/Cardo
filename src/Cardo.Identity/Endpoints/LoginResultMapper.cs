using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Endpoints;

/// <summary>登录各阶段结果到 HTTP 响应的统一映射，登录、MFA 与 Passkey 端点共用。</summary>
internal static class LoginResultMapper
{
    public static async Task<IResult> ToResultAsync(
        LoginOutcome outcome,
        SessionViewBuilder views,
        SessionRotationService rotation,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        switch (outcome.Status)
        {
            case LoginStatus.Success when outcome.User is not null
                                         && outcome.SessionId is not null
                                         && outcome.SessionExpiresAt is not null:
                var sid = Guid.Parse(outcome.SessionId);
                MfaChallengeCookie.Clear(httpContext);
                await rotation.CommitLoginAsync(
                    httpContext,
                    sid,
                    outcome.User.Id,
                    outcome.SessionExpiresAt.Value,
                    cancellationToken);

                return Results.Ok(new LoginResponse(
                    "ok",
                    null,
                    null,
                    await views.BuildAsync(outcome.User, cancellationToken),
                    outcome.RecoveryCodes));

            case LoginStatus.MfaRequired when outcome.ChallengeId is not null:
                WriteChallengeCookie(httpContext, outcome);
                return Results.Ok(new LoginResponse(
                    "mfa_required",
                    outcome.ChallengeId,
                    outcome.AllowedMethods,
                    null));

            case LoginStatus.MfaEnrollmentRequired when outcome.ChallengeId is not null:
                WriteChallengeCookie(httpContext, outcome);
                return Results.Ok(new LoginResponse(
                    "mfa_enrollment_required",
                    outcome.ChallengeId,
                    outcome.AllowedMethods,
                    null));

            case LoginStatus.LockedOut:
                return Error(StatusCodes.Status429TooManyRequests, "locked_out", "登录尝试过于频繁，请稍后再试。");

            case LoginStatus.AccountDisabled:
                return Error(StatusCodes.Status403Forbidden, "account_disabled", "账号已停用，请联系管理员。");

            case LoginStatus.AccountPending:
                return Error(StatusCodes.Status403Forbidden, "account_pending", "账号尚未激活，请使用邀请链接完成激活。");

            case LoginStatus.EmailNotVerified:
                return Error(StatusCodes.Status403Forbidden, "email_not_verified", "邮箱尚未验证，请先完成邮箱验证。");

            case LoginStatus.MfaLocked:
                return Error(
                    StatusCodes.Status403Forbidden,
                    "mfa_locked",
                    "多因素认证失败次数过多，请稍后再试。");

            case LoginStatus.MfaUnavailable:
                return Error(
                    StatusCodes.Status403Forbidden,
                    "mfa_unavailable",
                    "该账号要求多因素认证，但平台没有启用可用的认证方式，请联系管理员。");

            default:
                return Error(StatusCodes.Status401Unauthorized, "invalid_credentials", "登录名或密码不正确。");
        }
    }

    public static IResult Error(int statusCode, string code, string message)
        => Results.Json(new ApiError(code, message), statusCode: statusCode);

    private static void WriteChallengeCookie(HttpContext httpContext, LoginOutcome outcome)
    {
        if (outcome.ChallengeId is { } challengeId && !string.IsNullOrWhiteSpace(outcome.ChallengeToken))
        {
            MfaChallengeCookie.Write(httpContext, challengeId, outcome.ChallengeToken);
        }
    }
}
