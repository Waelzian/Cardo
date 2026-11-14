namespace Mc609.Shared.Abstractions;

/// <summary>
/// 可预期的业务错误。由 BusinessErrorMiddleware 统一转成 JSON 响应，
/// 服务层只负责抛出，不关心 HTTP 状态码之外的细节。
/// </summary>
public sealed class BusinessErrorException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;

    public string Code { get; } = code;

    public static BusinessErrorException NotFound(string what)
        => new(404, "not_found", $"{what}不存在。");

    public static BusinessErrorException Conflict(string code, string message)
        => new(409, code, message);

    public static BusinessErrorException Invalid(string code, string message)
        => new(400, code, message);
}
