using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using Cardo.Platform.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Cardo.Platform.Http;

/// <summary>
/// 授权失败统一输出 JSON：401 unauthorized；403 区分普通权限、再认证与 MFA 绑定。
/// </summary>
public sealed class AuthorizationResultHandler(ILogger<AuthorizationResultHandler> logger)
    : IAuthorizationMiddlewareResultHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;

            // Bearer 请求按 RFC 6750 返回质询头；Cookie 会话不需要。
            if (context.Request.Headers.Authorization.ToString()
                .StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            }

            await WriteAsync(context, "unauthorized", "需要登录。");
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
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await WriteAsync(
                context,
                reason.Reason,
                reason.Reason == "mfa_enrollment_required"
                    ? "该操作需要多因素认证，请先绑定验证器或通行密钥。"
                    : "需要重新验证后才能执行该操作。",
                new Dictionary<string, object?>
                {
                    ["required"] = reason.Required,
                    ["windowSeconds"] = reason.WindowSeconds,
                });
            return;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await WriteAsync(context, "forbidden", "没有权限执行该操作。");
        logger.LogDebug("权限不足：{Path}", context.Request.Path);
    }

    private static async Task WriteAsync(
        HttpContext context,
        string code,
        string message,
        IReadOnlyDictionary<string, object?>? extra = null)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.ContentType = "application/json; charset=utf-8";

        object payload;

        if (IsServerApi(context.Request.Path))
        {
            var requestId = context.Items[BusinessErrorMiddleware.RequestIdItemKey] as string;

            payload = new
            {
                error = new
                {
                    code,
                    message,
                    details = extra is { Count: > 0 } ? extra : null,
                    requestId,
                },
            };
        }
        else
        {
            var legacy = new Dictionary<string, object?>
            {
                ["code"] = code,
                ["message"] = message,
            };

            if (extra is not null)
            {
                foreach (var pair in extra)
                {
                    legacy[pair.Key] = pair.Value;
                }
            }

            payload = legacy;
        }

        await context.Response.WriteAsync(
            JsonSerializer.Serialize(payload, JsonOptions));
    }

    private static bool IsServerApi(PathString path)
        => path.StartsWithSegments("/api/servers", StringComparison.OrdinalIgnoreCase)
           || path.StartsWithSegments("/server-agent", StringComparison.OrdinalIgnoreCase);
}
