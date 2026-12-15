using System.Text;
using System.Text.Json;

namespace Cardo.Observability.SecurityAudit;

/// <summary>游标：(occurred_at, id) 稳定排序；三个源各自独立，不共享游标。</summary>
public sealed record AuditCursor(DateTimeOffset At, string Id);

public static class AuditCursorCodec
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Encode(DateTimeOffset occurredAt, string id)
    {
        var payload = JsonSerializer.Serialize(new { at = occurredAt, id }, JsonOptions);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(payload))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static bool TryDecode(string? cursor, out AuditCursor? value)
    {
        value = null;

        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        try
        {
            var normalized = cursor.Replace('-', '+').Replace('_', '/');
            var padding = normalized.Length % 4;
            if (padding > 0)
            {
                normalized = normalized.PadRight(normalized.Length + (4 - padding), '=');
            }

            var payload = Encoding.UTF8.GetString(Convert.FromBase64String(normalized));
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            if (!root.TryGetProperty("at", out var at)
                || !root.TryGetProperty("id", out var idElement)
                || idElement.GetString() is not { } id)
            {
                return false;
            }

            value = new AuditCursor(at.GetDateTimeOffset(), id);
            return true;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }
}
