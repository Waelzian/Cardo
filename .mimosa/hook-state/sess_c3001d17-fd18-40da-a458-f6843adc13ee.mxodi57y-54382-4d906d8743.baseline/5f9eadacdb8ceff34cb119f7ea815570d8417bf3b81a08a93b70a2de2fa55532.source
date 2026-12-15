using System.Text;
using System.Text.Json;

namespace Cardo.ServerControl.Infrastructure;

/// <summary>游标中的排序键：时间戳 + 主键，二者同为降序。</summary>
public readonly record struct ServerCursorValue(DateTimeOffset Timestamp, Guid Id);

/// <summary>
/// 不透明游标编解码。编码为 base64url(JSON)，只暴露 <c>(created_at, id)</c>，
/// 不向客户端泄露 SQL 或表结构；非法输入统一返回 <c>false</c>。
/// </summary>
public static class ServerCursor
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Encode(DateTimeOffset timestamp, Guid id)
    {
        var payload = new CursorPayload(
            timestamp.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"),
            id.ToString("D"));

        var json = JsonSerializer.Serialize(payload, JsonOptions);
        return Base64UrlEncode(Encoding.UTF8.GetBytes(json));
    }

    public static bool TryDecode(string? value, out ServerCursorValue cursor)
    {
        cursor = default;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            var json = Base64UrlDecode(value);
            var payload = JsonSerializer.Deserialize<CursorPayload>(json, JsonOptions);

            if (payload is null
                || !DateTimeOffset.TryParse(payload.T, out var timestamp)
                || !Guid.TryParse(payload.Id, out var id))
            {
                return false;
            }

            cursor = new ServerCursorValue(timestamp.ToUniversalTime(), id);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return false;
        }
    }

    /// <summary>解析可选游标；缺省返回 <c>null</c>，非法返回 400 <c>invalid_cursor</c>。</summary>
    public static ServerCursorValue? ParseOrThrow(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return TryDecode(value, out var cursor)
            ? cursor
            : throw new Shared.Abstractions.BusinessErrorException(
                400,
                "invalid_cursor",
                "游标无效或已过期，请刷新后重试。");
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static string Base64UrlDecode(string value)
    {
        var normalized = value.Replace('-', '+').Replace('_', '/');
        var padding = normalized.Length % 4;

        if (padding > 0)
        {
            normalized = normalized.PadRight(normalized.Length + (4 - padding), '=');
        }

        return Encoding.UTF8.GetString(Convert.FromBase64String(normalized));
    }

    private sealed record CursorPayload(string T, string Id);
}
