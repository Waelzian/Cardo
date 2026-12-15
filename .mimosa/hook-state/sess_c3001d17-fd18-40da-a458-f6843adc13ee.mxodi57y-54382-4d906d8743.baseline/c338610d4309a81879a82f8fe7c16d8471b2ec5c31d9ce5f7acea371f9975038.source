namespace Cardo.Shared.Errors;

/// <summary>控制面与身份服务的统一错误契约；字段错误与追踪号在所有入口保持一致。</summary>
public sealed record ApiErrorResponse(
    string Code,
    string Message,
    IReadOnlyDictionary<string, object?>? Details,
    IReadOnlyDictionary<string, string[]>? FieldErrors,
    string TraceId);

public static class ApiErrorCodes
{
    public const string ValidationFailed = "validation_failed";
    public const string DownstreamError = "downstream_error";
    public const string InternalError = "internal_error";
}

public static class ApiErrorDetailKeys
{
    public const string ReasonCode = "reasonCode";
    public const string Remediation = "remediation";
    public const string UpstreamTraceId = "upstreamTraceId";
}
