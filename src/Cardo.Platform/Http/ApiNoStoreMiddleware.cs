using Microsoft.AspNetCore.Http;
namespace Cardo.Platform.Http;

/// <summary>所有 API 响应默认禁止缓存；OIDC discovery 与 JWKS 在端点上显式覆盖。</summary>
public sealed class ApiNoStoreMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.Headers.CacheControl = "no-store";
        }

        await next(context);
    }
}
