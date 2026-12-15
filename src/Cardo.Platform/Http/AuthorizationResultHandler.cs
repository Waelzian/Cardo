using Cardo.Platform.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Cardo.Platform.Http;

/// <summary>授权失败统一输出错误契约：401 unauthorized；403 区分普通权限、再认证与 MFA 绑定。</summary>
public sealed class AuthorizationResultHandler(
    ApiErrorWriter writer,
    ILogger<AuthorizationResultHandler> logger)
    : IAuthorizationMiddlewareResultHandler
{
    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;

            if (context.Request.Headers.Authorization.ToString()
                .StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            }

            await writer.WriteAsync(context, StatusCodes.Status401Unauthorized, "unauthorized", "需要登录。");
            return;
        }

        if (!authorizeResult.Forbidden)
        {
            await next(context);
            return;
        }

        var reason = authorizeResult.AuthorizationFailure?.FailureReasons
            .OfType<SensitiveOperationFailureReason>()
            .FirstOrDefault();

        if (reason is not null)
        {
            await writer.WriteAsync(
                context,
                StatusCodes.Status403Forbidden,
                reason.Reason,
                reason.Reason == "mfa_enrollment_required"
                    ? "该操作需要多因素认证，请先绑定验证器或通行密钥。"
                    : "需要重新验证后才能执行该操作。",
                details: new Dictionary<string, object?>
                {
                    ["required"] = reason.Required,
                    ["windowSeconds"] = reason.WindowSeconds,
                });
            return;
        }

        await writer.WriteAsync(
            context,
            StatusCodes.Status403Forbidden,
            "forbidden",
            "没有权限执行该操作。");
        logger.LogDebug("权限不足：{Path}", context.Request.Path);
    }
}
