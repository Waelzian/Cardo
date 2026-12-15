using System.Text.Json;
using Cardo.Shared.Errors;

namespace Cardo.Platform.Http;

public sealed record DownstreamError(
    int StatusCode,
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]>? FieldErrors,
    IReadOnlyDictionary<string, object?>? Details,
    string? TraceId);

/// <summary>
/// 把下游服务的 ProblemDetails / 旧包络 / 新统一包络映射为同一错误模型。
/// 5xx 保留原始 code 与 traceId；HTML 或非 JSON 响应不进入 message。
/// </summary>
public static class DownstreamErrorMapper
{
    private const int MaxBodyLength = 256 * 1024;

    public static DownstreamError Map(
        HttpResponseMessage response,
        string? body,
        string? fallbackTraceId = null)
    {
        var status = (int)response.StatusCode;

        if (IsHtml(body))
        {
            return new DownstreamError(
                status,
                ApiErrorCodes.DownstreamError,
                "下游服务返回异常响应。",
                null,
                null,
                ResolveHeaderTrace(response) ?? fallbackTraceId);
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return new DownstreamError(
                status,
                ApiErrorCodes.DownstreamError,
                "下游服务未返回错误详情。",
                null,
                null,
                ResolveHeaderTrace(response) ?? fallbackTraceId);
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Fallback(status, response, fallbackTraceId);
            }

            var root = document.RootElement;
            var nested = TryGetObject(root, "error");
            var source = nested ?? root;
            var details = ReadDetails(source) ?? ReadDetails(root);
            var fieldErrors = ReadFieldErrors(source) ?? ReadFieldErrors(root);
            var code = ReadString(source, "code")
                       ?? ReadString(root, "code")
                       ?? string.Empty;
            var message = ReadString(source, "message")
                          ?? ReadString(root, "message")
                          ?? ReadString(root, "detail")
                          ?? ReadString(root, "title")
                          ?? string.Empty;
            var traceId = ReadString(source, "traceId")
                          ?? ReadString(root, "traceId")
                          ?? ReadString(source, "requestId")
                          ?? ReadString(root, "requestId")
                          ?? ResolveHeaderTrace(response)
                          ?? fallbackTraceId;

            if (string.IsNullOrWhiteSpace(code))
            {
                code = fieldErrors is { Count: > 0 }
                    ? ApiErrorCodes.ValidationFailed
                    : ApiErrorCodes.DownstreamError;
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                message = fieldErrors is { Count: > 0 }
                    ? "请求参数校验失败。"
                    : "下游服务返回错误。";
            }

            return new DownstreamError(
                status,
                code,
                message,
                fieldErrors,
                details,
                traceId);
        }
        catch (JsonException)
        {
            return Fallback(status, response, fallbackTraceId);
        }
    }

    private static DownstreamError Fallback(
        int status,
        HttpResponseMessage response,
        string? fallbackTraceId)
        => new(
            status,
            ApiErrorCodes.DownstreamError,
            "下游服务返回异常响应。",
            null,
            null,
            ResolveHeaderTrace(response) ?? fallbackTraceId);

    private static bool IsHtml(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        var trimmed = body.TrimStart();
        return trimmed.StartsWith('<');
    }

    private static string? ResolveHeaderTrace(HttpResponseMessage response)
        => response.Headers.TryGetValues(RequestTrace.Header, out var values)
            ? values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
            : null;

    private static JsonElement? TryGetObject(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    private static string? ReadString(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static IReadOnlyDictionary<string, string[]>? ReadFieldErrors(JsonElement element)
    {
        var source = TryGetObject(element, "fieldErrors") ?? TryGetObject(element, "errors");
        if (source is null)
        {
            return null;
        }

        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var property in source.Value.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array)
            {
                var messages = property.Value.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString())
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Cast<string>()
                    .ToArray();
                if (messages.Length > 0)
                {
                    result[property.Name] = messages;
                }
            }
            else if (property.Value.ValueKind == JsonValueKind.String)
            {
                var message = property.Value.GetString();
                if (!string.IsNullOrWhiteSpace(message))
                {
                    result[property.Name] = [message];
                }
            }
        }

        return result.Count > 0 ? result : null;
    }

    private static IReadOnlyDictionary<string, object?>? ReadDetails(JsonElement element)
    {
        if (!element.TryGetProperty("details", out var value) || value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        try
        {
            return value.Deserialize<Dictionary<string, object?>>();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
