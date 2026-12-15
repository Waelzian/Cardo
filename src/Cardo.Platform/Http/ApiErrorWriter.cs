using System.Text.Json;
using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Cardo.Platform.Http;

/// <summary>统一写出错误响应；保留 LegacyEnvelope 开关供回退旧前端/旧消费者。</summary>
public sealed class ApiErrorWriter(IOptions<BusinessErrorOptions> options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task WriteAsync(
        HttpContext context,
        int statusCode,
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null,
        IReadOnlyDictionary<string, object?>? details = null,
        string? traceId = null,
        IReadOnlyDictionary<string, string[]>? headers = null,
        CancellationToken cancellationToken = default)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        var resolvedTraceId = traceId ?? RequestTrace.GetOrCreate(context);
        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";

        if (headers is not null)
        {
            foreach (var header in headers)
            {
                context.Response.Headers[header.Key] = header.Value;
            }
        }

        context.Response.Headers[RequestTrace.Header] = resolvedTraceId;

        if (!options.Value.LegacyEnvelope)
        {
            var payload = new ApiErrorResponse(
                code,
                message,
                details is { Count: > 0 } ? details : null,
                errors is { Count: > 0 } ? errors : null,
                resolvedTraceId);

            await context.Response.WriteAsync(
                JsonSerializer.Serialize(payload, JsonOptions),
                cancellationToken);
            return;
        }

        var legacy = WriteLegacyPayload(context, code, message, errors, details, resolvedTraceId);
        await context.Response.WriteAsync(JsonSerializer.Serialize(legacy, JsonOptions), cancellationToken);
    }

    private static object WriteLegacyPayload(
        HttpContext context,
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? errors,
        IReadOnlyDictionary<string, object?>? details,
        string traceId)
    {
        var serverApi = IsServerApi(context.Request.Path);

        if (serverApi)
        {
            var merged = details is null
                ? new Dictionary<string, object?>()
                : new Dictionary<string, object?>(details);

            if (errors is { Count: > 0 })
            {
                merged["fields"] = errors;
            }

            return new
            {
                error = new
                {
                    code,
                    message,
                    details = merged.Count > 0 ? merged : null,
                    requestId = traceId,
                },
            };
        }

        var legacy = new Dictionary<string, object?>
        {
            ["code"] = code,
            ["message"] = message,
        };

        if (errors is { Count: > 0 })
        {
            legacy["errors"] = errors;
        }

        if (details is { Count: > 0 })
        {
            legacy["details"] = details;
        }

        return legacy;
    }

    private static bool IsServerApi(PathString path)
        => path.StartsWithSegments("/api/servers", StringComparison.OrdinalIgnoreCase)
           || path.StartsWithSegments("/server-agent", StringComparison.OrdinalIgnoreCase);
}
