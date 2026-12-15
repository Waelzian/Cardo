using Microsoft.AspNetCore.Http;

namespace Cardo.Platform.Http;

/// <summary>为每个请求固定 traceId，并在响应头返回，供页面与下游服务关联。</summary>
public sealed class RequestTraceMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var traceId = RequestTrace.GetOrCreate(context);

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[RequestTrace.Header] = traceId;
            return Task.CompletedTask;
        });

        await next(context);
    }
}
