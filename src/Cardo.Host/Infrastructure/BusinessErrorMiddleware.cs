using System.Text.Json;
using Cardo.Shared.Abstractions;

namespace Cardo.Host.Infrastructure;

/// <summary>把业务错误统一转换成 JSON，端点里不必逐个 catch。</summary>
public sealed class BusinessErrorMiddleware(RequestDelegate next, ILogger<BusinessErrorMiddleware> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BusinessErrorException ex)
        {
            if (context.Response.HasStarted)
            {
                logger.LogWarning(ex, "响应已开始写入，无法转换为业务错误。");
                throw;
            }

            context.Response.Clear();
            context.Response.StatusCode = ex.StatusCode;
            context.Response.ContentType = "application/json; charset=utf-8";

            var payload = new Dictionary<string, object?>
            {
                ["code"] = ex.Code,
                ["message"] = ex.Message,
            };

            if (ex.Errors is { Count: > 0 })
            {
                payload["errors"] = ex.Errors;
            }

            await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions));
        }
    }
}
