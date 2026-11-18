using System.Text.Json;
using Mc609.Management.Infrastructure;
using Mc609.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;

namespace Mc609.Host.Infrastructure;

/// <summary>
/// 敏感操作失败时返回控制台约定的 403 JSON：
/// <c>{ "error": "reauth_required", "required": "mfa|reauth", "window_seconds": 900 }</c>。
/// 其他授权失败继续走默认处理器。
/// </summary>
public sealed class Mc609AuthorizationMiddlewareResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler fallback = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden
            && policy.Requirements.OfType<SensitiveOperationRequirement>().Any()
            && authorizeResult.AuthorizationFailure?.FailureReasons
                .OfType<SensitiveOperationFailureReason>()
                .FirstOrDefault() is { } failure)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.Headers.CacheControl = "no-store";

            await context.Response.WriteAsync(JsonSerializer.Serialize(
                new
                {
                    error = failure.Reason,
                    required = failure.Required,
                    window_seconds = failure.WindowSeconds,
                },
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));

            return;
        }

        await fallback.HandleAsync(next, context, policy, authorizeResult);
    }
}
