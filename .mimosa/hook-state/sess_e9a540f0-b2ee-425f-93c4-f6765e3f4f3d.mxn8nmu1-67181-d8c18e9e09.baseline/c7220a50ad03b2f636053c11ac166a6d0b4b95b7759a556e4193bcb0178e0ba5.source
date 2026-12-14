namespace Cardo.Shared.Abstractions;

/// <summary>
/// 可预期的业务错误。由 BusinessErrorMiddleware 统一转成 JSON 响应，
/// 服务层只负责抛出，不关心 HTTP 状态码之外的细节。
/// 需要前端定位到具体字段时，附带 <see cref="Errors"/>：键为字段路径，值为错误消息。
/// <see cref="Details"/> 用于承载机器可读的附加信息（如哈希、受影响用户）。
/// </summary>
public sealed class BusinessErrorException(
    int statusCode,
    string code,
    string message,
    IReadOnlyDictionary<string, string[]>? errors = null,
    IReadOnlyDictionary<string, object?>? details = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    public string Code { get; } = code;

    public IReadOnlyDictionary<string, string[]>? Errors { get; } = errors;

    public IReadOnlyDictionary<string, object?>? Details { get; } = details;

    public static BusinessErrorException NotFound(string what)
        => new(404, "not_found", $"{what}不存在。");

    public static BusinessErrorException Conflict(string code, string message)
        => new(409, code, message);

    public static BusinessErrorException Invalid(
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? errors = null)
        => new(400, code, message, errors);

    /// <summary>单字段校验错误：键为 <c>插件.字段</c> 或纯插件名。</summary>
    public static BusinessErrorException InvalidField(
        string code,
        string field,
        string message)
        => new(400, code, message, new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>带机器可读详情的冲突错误。</summary>
    public static BusinessErrorException ConflictWithDetails(
        string code,
        string message,
        IReadOnlyDictionary<string, object?> details)
        => new(409, code, message, null, details);

    /// <summary>带机器可读详情的权限错误。</summary>
    public static BusinessErrorException Forbidden(
        string code,
        string message,
        IReadOnlyDictionary<string, object?>? details = null)
        => new(403, code, message, null, details);
}
