using Cardo.Platform.Http;
using System.Text.Json;
using Cardo.Platform;
using Cardo.Shared;

namespace Cardo.Host.Infrastructure;

/// <summary>
/// 统一的请求前置检查：变更请求必须带自定义头（阻断跨站表单提交），
/// 未初始化时除初始化与公开接口外一律拒绝。
/// </summary>
public sealed class RequestGuardMiddleware(RequestDelegate next)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(
        HttpContext context,
        IInitializationState initialization,
        ILogger<RequestGuardMiddleware> logger)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        if (!IsSafeMethod(context.Request.Method)
            && !IsBearerRequest(context.Request)
            && !HasConsoleHeader(context.Request))
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, "invalid_request", "缺少必要的请求头。");
            return;
        }

        if (!context.Request.Path.StartsWithSegments("/api/setup")
            && !context.Request.Path.StartsWithSegments("/api/public"))
        {
            bool initialized;

            try
            {
                initialized = await initialization.IsInitializedAsync(context.RequestAborted);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "读取初始化状态失败。");
                await WriteErrorAsync(
                    context,
                    StatusCodes.Status503ServiceUnavailable,
                    "database_unavailable",
                    "数据库暂不可用。");
                return;
            }

            if (!initialized)
            {
                await WriteErrorAsync(
                    context,
                    StatusCodes.Status503ServiceUnavailable,
                    "not_initialized",
                    "平台尚未初始化。");
                return;
            }
        }

        await next(context);
    }

    private static bool IsSafeMethod(string method)
        => HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

    /// <summary>变更请求必须带控制台专用值；只校验存在会被跨站请求用任意值绕过。</summary>
    private static bool HasConsoleHeader(HttpRequest request)
        => string.Equals(
            request.Headers[CardoDefaults.RequestedWithHeader].ToString(),
            CardoDefaults.RequestedWithValue,
            StringComparison.Ordinal);

    /// <summary>Bearer 请求不依赖 Cookie，浏览器无法跨站自动携带 Authorization，无需 CSRF 头。</summary>
    private static bool IsBearerRequest(HttpRequest request)
        => request.Headers.Authorization.ToString()
            .StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);

    private static async Task WriteErrorAsync(HttpContext context, int statusCode, string code, string message)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";

        object payload = context.Request.Path.StartsWithSegments(
            "/api/servers",
            StringComparison.OrdinalIgnoreCase)
            ? new
            {
                error = new
                {
                    code,
                    message,
                    details = (object?)null,
                    requestId = context.Items[BusinessErrorMiddleware.RequestIdItemKey] as string,
                },
            }
            : new { code, message };

        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
    }
}
