using Cardo.Identity.Settings;
using Cardo.Shared;

namespace Cardo.IdpHost.Infrastructure;

/// <summary>
/// IdP 请求前置检查：变更请求必须带控制台头（跨站表单防护）；未初始化时
/// 除内部初始化与公开接口外一律 503。OIDC /connect 端点不走此中间件。
/// </summary>
public sealed class IdpRequestGuardMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        IIdpInitializationState initialization,
        ILogger<IdpRequestGuardMiddleware> logger)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await next(context);
            return;
        }

        // 内部 API 由服务令牌保护，且初始化接口必须在未初始化时可用。
        if (context.Request.Path.StartsWithSegments("/api/internal"))
        {
            await next(context);
            return;
        }

        if (!IsSafeMethod(context.Request.Method)
            && !IsBearerRequest(context.Request)
            && !HasConsoleHeader(context.Request))
        {
            await WriteErrorAsync(
                context,
                StatusCodes.Status400BadRequest,
                "invalid_request",
                "缺少必要的请求头。");
            return;
        }

        if (!context.Request.Path.StartsWithSegments("/api/public"))
        {
            bool initialized;

            try
            {
                initialized = await initialization.IsInitializedAsync(context.RequestAborted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "IdP 初始化状态检查失败。");
                initialized = false;
            }

            if (!initialized)
            {
                await WriteErrorAsync(
                    context,
                    StatusCodes.Status503ServiceUnavailable,
                    "idp_not_initialized",
                    "身份服务尚未初始化，请先在控制面完成初始化。");
                return;
            }
        }

        await next(context);
    }

    private static bool IsSafeMethod(string method)
        => HttpMethods.IsGet(method)
           || HttpMethods.IsHead(method)
           || HttpMethods.IsOptions(method)
           || HttpMethods.IsTrace(method);

    private static bool IsBearerRequest(HttpRequest request)
        => request.Headers.Authorization.ToString()
            .StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);

    private static bool HasConsoleHeader(HttpRequest request)
        => string.Equals(
            request.Headers[CardoDefaults.RequestedWithHeader].ToString(),
            CardoDefaults.RequestedWithValue,
            StringComparison.Ordinal);

    private static async Task WriteErrorAsync(
        HttpContext context,
        int statusCode,
        string code,
        string message)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsJsonAsync(new { code, message });
    }
}
