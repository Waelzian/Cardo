using Microsoft.AspNetCore.Http;

namespace Cardo.Platform.Http;

/// <summary>请求追踪号：沿用上游传入的合法 X-Request-Id，否则生成 UUIDv7。</summary>
public static class RequestTrace
{
    public const string Header = "X-Request-Id";
    public const string ItemKey = "cardo.trace_id";

    public static string Resolve(HttpRequest request)
    {
        var supplied = request.Headers[Header].ToString().Trim();

        return supplied.Length is > 0 and <= 128 && supplied.All(char.IsAscii)
            ? supplied
            : Guid.CreateVersion7().ToString();
    }

    public static string GetOrCreate(HttpContext context)
    {
        if (context.Items[ItemKey] is string existing && existing.Length > 0)
        {
            return existing;
        }

        var traceId = Resolve(context.Request);
        context.Items[ItemKey] = traceId;
        return traceId;
    }

    public static string Get(HttpContext context)
        => context.Items[ItemKey] is string value && value.Length > 0
            ? value
            : GetOrCreate(context);
}
